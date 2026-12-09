"""Key failover and bounded retry (GeminiKeyPool). No network: scripted fake clients, a fake clock and a
recording sleep, so every wait is asserted exactly and nothing really waits."""

import logging
import ssl

import httpx
import pytest
from google.genai import errors

from app.providers.base import ProviderError
from app.providers.gemini_keys import GeminiKeyPool, RetryPolicy, create_client

KEYS = [("key1", "SECRET-VALUE-ONE"), ("key2", "SECRET-VALUE-TWO"), ("key3", "SECRET-VALUE-THREE")]


def api_error(code: int, status: str, message: str = "", details: list | None = None) -> errors.APIError:
    body = {"error": {"code": code, "status": status, "message": message, "details": details or []}}
    cls = errors.ServerError if code >= 500 else errors.ClientError
    return cls(code, body)


BAD_KEY = lambda: api_error(  # noqa: E731
    400,
    "INVALID_ARGUMENT",
    "API key not valid. Please pass a valid API key.",
    [{"reason": "API_KEY_INVALID"}],
)
PROJECT_DISABLED = lambda: api_error(403, "PERMISSION_DENIED", "Generative Language API is disabled")  # noqa: E731
OVERLOADED = lambda: api_error(503, "UNAVAILABLE", "The model is overloaded")  # noqa: E731
QUOTA = lambda: api_error(429, "RESOURCE_EXHAUSTED", "Quota exceeded")  # noqa: E731


def quota_with_delay(seconds: str) -> errors.APIError:
    return api_error(
        429,
        "RESOURCE_EXHAUSTED",
        "Quota exceeded",
        [{"@type": "type.googleapis.com/google.rpc.RetryInfo", "retryDelay": seconds}],
    )


class Harness:
    """Scripted outcomes per key value; a fake monotonic clock advanced by sleeps and call latency."""

    def __init__(self, script: dict[str, list], policy: RetryPolicy | None = None, call_seconds: float = 0.0):
        self.script = script
        self.calls: list[str] = []
        self.sleeps: list[float] = []
        self.now = 0.0
        self.call_seconds = call_seconds
        self.pool = GeminiKeyPool(
            [k for k in KEYS if k[1] in script],
            timeout_seconds=15,
            policy=policy or RetryPolicy(max_attempts=3, retry_budget_seconds=20),
            client_factory=lambda value, _timeout: value,  # the "client" is just the key value
            sleep=self._sleep,
            clock=lambda: self.now,
            jitter=lambda: 1.0,  # deterministic backoff: 0.5, 1.0, 2.0 ...
        )

    async def _sleep(self, seconds: float) -> None:
        self.sleeps.append(seconds)
        self.now += seconds

    async def _fn(self, client: str):
        self.calls.append(next(label for label, value in KEYS if value == client))
        self.now += self.call_seconds
        outcome = self.script[client].pop(0)
        if isinstance(outcome, BaseException):
            raise outcome
        return outcome

    async def call(self):
        return await self.pool.call("generate_content", self._fn)


def script(*outcomes_per_key: list) -> dict[str, list]:
    return {KEYS[i][1]: list(outcomes) for i, outcomes in enumerate(outcomes_per_key)}


# ---------- failover to a backup key ----------


async def test_rejected_primary_key_fails_over_to_backup_without_waiting():
    h = Harness(script([BAD_KEY()], ["ok-from-key2"]))
    assert await h.call() == "ok-from-key2"
    assert h.calls == ["key1", "key2"]
    assert h.sleeps == []


async def test_disabled_project_403_fails_over_to_backup():
    h = Harness(script([PROJECT_DISABLED()], ["ok"]))
    assert await h.call() == "ok"
    assert h.calls == ["key1", "key2"]


async def test_all_keys_rejected_is_auth_failed_and_each_key_is_tried_once():
    h = Harness(script([BAD_KEY()], [PROJECT_DISABLED()], [BAD_KEY()]))
    with pytest.raises(ProviderError) as info:
        await h.call()
    assert info.value.code == "auth_failed"
    assert h.calls == ["key1", "key2", "key3"]
    assert h.sleeps == []


async def test_rejected_key_is_skipped_during_cooldown_and_retried_after_it():
    h = Harness(
        script([BAD_KEY(), "key1-fixed"], ["ok-1", "ok-2"]),
        RetryPolicy(rejected_key_cooldown_seconds=600),
    )
    assert await h.call() == "ok-1"
    assert await h.call() == "ok-2"  # key1 is cooling down: straight to key2
    assert h.calls == ["key1", "key2", "key2"]

    h.now += 601
    assert await h.call() == "key1-fixed"  # cooldown over: the primary is used again
    assert h.calls[-1] == "key1"


async def test_missing_keys_cannot_build_a_pool():
    with pytest.raises(ValueError):
        GeminiKeyPool([], 15, RetryPolicy(), client_factory=lambda v, t: v)


# ---------- retry with exponential backoff (same key) ----------


async def test_overload_is_retried_on_the_same_key_with_exponential_backoff():
    h = Harness(script([OVERLOADED(), OVERLOADED(), "ok"], ["never"]))
    assert await h.call() == "ok"
    assert h.calls == ["key1", "key1", "key1"]
    assert h.sleeps == [0.5, 1.0]


async def test_network_timeout_is_retried():
    h = Harness(script([httpx.ReadTimeout("timed out"), "ok"]))
    assert await h.call() == "ok"
    assert h.sleeps == [0.5]


async def test_transient_failures_stop_at_max_attempts_and_never_switch_keys():
    h = Harness(script([OVERLOADED(), OVERLOADED(), OVERLOADED()], ["never"]))
    with pytest.raises(ProviderError) as info:
        await h.call()
    assert info.value.code == "unavailable"
    assert h.calls == ["key1", "key1", "key1"]  # an outage is provider-wide: no failover
    assert h.sleeps == [0.5, 1.0]


async def test_total_retry_budget_bounds_the_waiting():
    # Each attempt takes 0.4s; budget 1.5s. After attempt 2 (t=1.3s) the next 1.0s wait would end past it.
    h = Harness(
        script([OVERLOADED(), OVERLOADED(), "never reached"]),
        RetryPolicy(max_attempts=5, retry_budget_seconds=1.5),
        call_seconds=0.4,
    )
    with pytest.raises(ProviderError) as info:
        await h.call()
    assert info.value.code == "unavailable"
    assert h.calls == ["key1", "key1"]
    assert h.sleeps == [0.5]


async def test_backoff_is_capped():
    policy = RetryPolicy(backoff_initial_seconds=0.5, backoff_max_seconds=4.0)
    assert [policy.backoff(n, 1.0) for n in range(1, 7)] == [0.5, 1.0, 2.0, 4.0, 4.0, 4.0]


# ---------- quota: respected, never bypassed with another key ----------


async def test_quota_without_server_delay_fails_fast_and_never_uses_a_backup_key():
    h = Harness(script([QUOTA()], ["must-not-be-used"]))
    with pytest.raises(ProviderError) as info:
        await h.call()
    assert info.value.code == "quota_exceeded"
    assert h.calls == ["key1"]
    assert h.sleeps == []


async def test_quota_with_short_server_delay_waits_exactly_that_on_the_same_key():
    h = Harness(script([quota_with_delay("2s"), "ok"], ["must-not-be-used"]))
    assert await h.call() == "ok"
    assert h.calls == ["key1", "key1"]
    assert h.sleeps == [2.0]


async def test_quota_with_server_delay_beyond_the_budget_fails_fast():
    h = Harness(script([quota_with_delay("37s")], ["must-not-be-used"]))
    with pytest.raises(ProviderError) as info:
        await h.call()
    assert info.value.code == "quota_exceeded"
    assert h.calls == ["key1"]
    assert h.sleeps == []


# ---------- errors that must not be retried ----------


@pytest.mark.parametrize(
    "error",
    [
        api_error(400, "INVALID_ARGUMENT", "Request contains an invalid argument."),
        api_error(404, "NOT_FOUND", "models/gemini-x is not found"),
    ],
)
async def test_invalid_request_is_not_retried_and_not_failed_over(error):
    h = Harness(script([error], ["must-not-be-used"]))
    with pytest.raises(ProviderError) as info:
        await h.call()
    assert info.value.code == "bad_request"
    assert h.calls == ["key1"]
    assert h.sleeps == []


async def test_tls_verification_failure_is_not_retried():
    wrapped = httpx.ConnectError("connect failed")
    wrapped.__cause__ = ssl.SSLCertVerificationError("certificate verify failed: unable to get local issuer")
    h = Harness(script([wrapped]))
    with pytest.raises(ProviderError) as info:
        await h.call()
    assert info.value.code == "bad_request"
    assert h.calls == ["key1"]


async def test_unexpected_exception_is_not_retried():
    h = Harness(script([ValueError("bug")]))
    with pytest.raises(ProviderError) as info:
        await h.call()
    assert info.value.code == "unavailable"
    assert h.calls == ["key1"]


# ---------- logging and SDK settings ----------


async def test_logs_name_the_logical_key_but_never_its_value(caplog):
    h = Harness(script([BAD_KEY()], ["ok"]))
    with caplog.at_level(logging.DEBUG):
        await h.call()
    assert "key=key1 attempt=1 failed kind=key_rejected" in caplog.text
    assert "key=key2 attempt=1 ok" in caplog.text
    for _, value in KEYS:
        assert value not in caplog.text


def test_sdk_internal_retries_are_disabled_so_attempts_are_not_multiplied():
    client = create_client("dummy-key-for-construction-only", 15)
    options = client._api_client._http_options  # SDK internals: no public getter
    assert options.retry_options is not None and options.retry_options.attempts == 1
    assert options.timeout == 15_000
