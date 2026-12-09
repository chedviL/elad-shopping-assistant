"""Gemini key failover + bounded retry. Lives entirely in the provider layer: the orchestrator only ever
sees a successful result or a ProviderError with a neutral `code`.

Policy (deliberately small):

| Failure                                   | Retry same key?              | Next key?  | Final code     |
|-------------------------------------------|------------------------------|------------|----------------|
| Key/project rejected (401, 403, bad key)  | no                           | yes        | auth_failed    |
| Quota / rate limit (429)                  | only if the server's own     | NEVER      | quota_exceeded |
|                                           | retry delay fits the budget  |            |                |
| Overload / server error (408, 5xx)        | yes, exponential backoff     | no         | unavailable    |
| Network / timeout                         | yes, exponential backoff     | no         | unavailable    |
| Invalid request (other 4xx)               | no                           | no         | bad_request    |

Why no key switch on 429 or 5xx: a quota limit must be respected, not bypassed with another project's
key; and an overload or outage is provider-wide, so another key would not help. Backup keys exist for
resilience against one key/project being revoked, disabled or misconfigured.

Bounds: at most `max_attempts` attempts per key for transient failures, and no attempt or wait starts
after `retry_budget_seconds` (worst case ≈ budget + one attempt timeout). The SDK's own retries are
switched off so attempts are never multiplied.
"""

import asyncio
import logging
import random
import re
import ssl
import time
from collections.abc import Awaitable, Callable
from dataclasses import dataclass
from enum import StrEnum
from typing import Any, TypeVar

import httpx
from google import genai
from google.genai import errors, types

from app.core.context import correlation_id_var
from app.providers.base import ProviderError

try:  # google-genai may use the httpx2 fork as its transport; treat its network errors the same way.
    import httpx2

    _TRANSPORT_ERRORS: tuple[type[BaseException], ...] = (httpx.TransportError, httpx2.TransportError)
except ImportError:  # pragma: no cover
    _TRANSPORT_ERRORS = (httpx.TransportError,)

logger = logging.getLogger(__name__)
T = TypeVar("T")


class FailureKind(StrEnum):
    KEY_REJECTED = "key_rejected"
    QUOTA = "quota"
    TRANSIENT = "transient"  # provider overload / server error
    NETWORK = "network"
    BAD_REQUEST = "bad_request"
    UNEXPECTED = "unexpected"


@dataclass(frozen=True)
class Failure:
    kind: FailureKind
    status: str  # short, safe description for logs (HTTP code + status), never the key or the payload
    retry_after: float | None = None  # seconds, only when the server said so (429)


@dataclass(frozen=True)
class RetryPolicy:
    max_attempts: int = 3
    retry_budget_seconds: float = 20.0
    backoff_initial_seconds: float = 0.5
    backoff_max_seconds: float = 4.0
    rejected_key_cooldown_seconds: float = 600.0

    def backoff(self, attempt: int, jitter: float) -> float:
        """Exponential: initial, 2x, 4x ... capped; jitter in [0.5, 1] spreads concurrent retries."""
        return min(self.backoff_max_seconds, self.backoff_initial_seconds * 2 ** (attempt - 1)) * jitter


def classify(ex: BaseException) -> Failure:
    if isinstance(ex, errors.APIError):
        code = int(ex.code or 0)
        status = f"HTTP {code} {ex.status or ''}".strip()
        if code in (401, 403) or (code == 400 and _is_key_error(ex)):
            return Failure(FailureKind.KEY_REJECTED, status)
        if code == 429:
            return Failure(FailureKind.QUOTA, status, _server_retry_delay(ex))
        if code == 408 or code >= 500:
            return Failure(FailureKind.TRANSIENT, status)
        return Failure(FailureKind.BAD_REQUEST, status)
    if _caused_by(ex, ssl.SSLCertVerificationError):
        # A certificate problem is a configuration/security issue, not a blip: do not hammer it.
        return Failure(FailureKind.BAD_REQUEST, "TLS certificate verification failed")
    if isinstance(ex, (*_TRANSPORT_ERRORS, TimeoutError, ConnectionError)):
        return Failure(FailureKind.NETWORK, type(ex).__name__)
    return Failure(FailureKind.UNEXPECTED, type(ex).__name__)


def _caused_by(ex: BaseException, kind: type[BaseException]) -> bool:
    """True if `ex` or anything in its cause/context chain is `kind` (httpx wraps SSL errors)."""
    seen: set[int] = set()
    current: BaseException | None = ex
    while current is not None and id(current) not in seen:
        if isinstance(current, kind):
            return True
        seen.add(id(current))
        current = current.__cause__ or current.__context__
    return False


def _is_key_error(ex: errors.APIError) -> bool:
    # Gemini answers an invalid/expired key with 400 INVALID_ARGUMENT + reason API_KEY_INVALID.
    return "API_KEY_INVALID" in str(ex.details) or "api key" in (ex.message or "").lower()


_DELAY = re.compile(r"^(\d+(?:\.\d+)?)s$")


def _server_retry_delay(ex: errors.APIError) -> float | None:
    """google.rpc.RetryInfo.retryDelay (e.g. "37s") from a 429 body, if present."""
    try:
        for detail in ex.details.get("error", {}).get("details", []):
            if str(detail.get("@type", "")).endswith("google.rpc.RetryInfo"):
                match = _DELAY.match(str(detail.get("retryDelay", "")))
                if match:
                    return float(match.group(1))
    except AttributeError:
        return None
    return None


def create_client(api_key: str, timeout_seconds: float) -> genai.Client:
    return genai.Client(
        api_key=api_key,
        http_options=types.HttpOptions(
            timeout=int(timeout_seconds * 1000),
            retry_options=types.HttpRetryOptions(attempts=1),  # retries are owned by GeminiKeyPool
        ),
    )


class GeminiKeyPool:
    """Ordered keys (primary first). One SDK client per key, created once and shared."""

    def __init__(
        self,
        keys: list[tuple[str, str]],
        timeout_seconds: float,
        policy: RetryPolicy,
        *,
        client_factory: Callable[[str, float], Any] = create_client,
        sleep: Callable[[float], Awaitable[None]] = asyncio.sleep,
        clock: Callable[[], float] = time.monotonic,
        jitter: Callable[[], float] = lambda: random.uniform(0.5, 1.0),
    ) -> None:
        if not keys:
            raise ValueError("GeminiKeyPool needs at least one key")
        self._clients = [(label, client_factory(value, timeout_seconds)) for label, value in keys]
        self._policy = policy
        self._sleep = sleep
        self._clock = clock
        self._jitter = jitter
        self._rejected_until: dict[str, float] = {}

    @property
    def labels(self) -> list[str]:
        return [label for label, _ in self._clients]

    async def call(self, operation: str, fn: Callable[[Any], Awaitable[T]]) -> T:
        deadline = self._clock() + self._policy.retry_budget_seconds
        rejected = 0
        for label, client in self._candidates():
            result = await self._call_one_key(operation, label, client, fn, deadline)
            if result is not _KEY_REJECTED:
                return result  # type: ignore[return-value]
            rejected += 1
        raise ProviderError(f"all {rejected} configured Gemini key(s) were rejected", code="auth_failed")

    def _candidates(self) -> list[tuple[str, Any]]:
        """Keys not recently rejected, in priority order. If every key is cooling down, try them all
        anyway: the problem may have been fixed, and a request should not fail without one real try."""
        now = self._clock()
        usable = [(label, c) for label, c in self._clients if self._rejected_until.get(label, 0) <= now]
        skipped = [label for label, _ in self._clients if self._rejected_until.get(label, 0) > now]
        if skipped and usable:
            logger.info("gemini skipping recently rejected key(s): %s", ",".join(skipped))
        return usable or list(self._clients)

    async def _call_one_key(self, operation, label, client, fn, deadline):
        attempt = 0
        while True:
            attempt += 1
            started = self._clock()
            try:
                result = await fn(client)
            except Exception as ex:  # classified below; nothing is swallowed silently
                failure = classify(ex)
                logger.warning(
                    "gemini %s key=%s attempt=%d failed kind=%s status=%s correlation=%s",
                    operation,
                    label,
                    attempt,
                    failure.kind,
                    failure.status,
                    correlation_id_var.get(),
                )
                delay = self._decide(failure, attempt, label, deadline, ex)
                if delay is None:
                    return _KEY_REJECTED
                await self._sleep(delay)
                continue
            logger.info(
                "gemini %s key=%s attempt=%d ok in %.0f ms correlation=%s",
                operation,
                label,
                attempt,
                (self._clock() - started) * 1000,
                correlation_id_var.get(),
            )
            if label in self._rejected_until:
                del self._rejected_until[label]
            return result

    def _decide(
        self, failure: Failure, attempt: int, label: str, deadline: float, ex: Exception
    ) -> float | None:
        """Returns the wait before retrying the same key, None to move to the next key, or raises."""
        policy = self._policy
        if failure.kind is FailureKind.KEY_REJECTED:
            self._rejected_until[label] = self._clock() + policy.rejected_key_cooldown_seconds
            return None
        if failure.kind is FailureKind.BAD_REQUEST:
            raise ProviderError(f"Gemini rejected the request ({failure.status})", code="bad_request") from ex
        if failure.kind is FailureKind.UNEXPECTED:
            raise ProviderError(f"Gemini call failed ({failure.status})", code="unavailable") from ex

        if failure.kind is FailureKind.QUOTA:
            wait = failure.retry_after
            if wait is None or attempt >= policy.max_attempts or self._clock() + wait > deadline:
                raise ProviderError(
                    f"Gemini quota/rate limit ({failure.status})", code="quota_exceeded"
                ) from ex
            return wait

        # TRANSIENT or NETWORK
        wait = policy.backoff(attempt, self._jitter())
        if attempt >= policy.max_attempts or self._clock() + wait > deadline:
            raise ProviderError(
                f"Gemini unavailable after {attempt} attempt(s) ({failure.status})", code="unavailable"
            ) from ex
        return wait


_KEY_REJECTED = object()
