import time

import httpx
import pytest

from app.core.config import Settings
from app.core.google_identity import InboundVerifier, OutboundIdToken
from tests.conftest import AUTH, client_for


def test_health_is_public_and_reveals_nothing(client):
    response = client.get("/health")
    assert response.status_code == 200
    assert response.json() == {"status": "ok"}


def test_internal_route_requires_token(client):
    assert client.get("/internal/status").status_code == 401


def test_internal_route_rejects_wrong_token(client):
    assert client.get("/internal/status", headers={"Authorization": "Bearer nope"}).status_code == 401


def test_internal_route_accepts_correct_token(client):
    response = client.get("/internal/status", headers=AUTH)
    assert response.status_code == 200
    body = response.json()
    assert body["llmProvider"] == "fake"
    assert body["embeddingDimensions"] == 768


def test_fails_closed_when_no_token_is_configured():
    with client_for(ai_service_token="") as c:
        assert c.get("/internal/status", headers={"Authorization": "Bearer "}).status_code == 401
        assert c.get("/internal/status", headers=AUTH).status_code == 401


# ---- GCP mode: Google-signed ID tokens (verification stubbed; no network) ----


DOTNET_SA = "dotnet@demo.iam.gserviceaccount.com"


def _claims(email: str = DOTNET_SA, verified: bool = True) -> dict:
    return {
        "iss": "https://accounts.google.com",
        "email": email,
        "email_verified": verified,
        "exp": time.time() + 600,
    }


async def test_google_mode_accepts_only_the_dotnet_service_account_and_remembers_a_verified_token() -> None:
    calls: list[str] = []

    def verify(token: str, audience: str) -> dict:
        calls.append(token)
        assert audience == "https://ai.example.test"
        if token == "bad-signature":
            raise ValueError("invalid signature")
        return {
            "good": _claims(),
            "other": _claims("someone@else.test"),
            "unverified": _claims(verified=False),
        }[token]

    verifier = InboundVerifier("https://ai.example.test", DOTNET_SA, verify)
    assert await verifier.is_allowed("good") and await verifier.is_allowed("good")
    assert calls.count("good") == 1  # cached until it expires
    for token in ("other", "unverified", "bad-signature"):
        assert not await verifier.is_allowed(token)


def test_google_mode_rejects_requests_without_a_valid_token(monkeypatch) -> None:
    with client_for(
        ai_service_token="",
        tools_service_token="",
        service_auth_mode="google",
        service_auth_audience="https://ai.example.test",
        service_auth_allowed_caller=DOTNET_SA,
    ) as c:
        assert c.get("/internal/status").status_code == 401
        assert c.get("/internal/status", headers=AUTH).status_code == 401  # a static token is not an ID token


def test_google_mode_requires_its_settings_and_forbids_static_tokens() -> None:
    with pytest.raises(ValueError, match="SERVICE_AUTH_AUDIENCE"):
        Settings(ai_provider="fake", service_auth_mode="google")
    with pytest.raises(ValueError, match="development-only"):
        Settings(ai_provider="fake", service_auth_mode="google", service_auth_audience="https://a.test",
                 service_auth_allowed_caller=DOTNET_SA, tools_service_token="x")  # fmt: skip


def test_static_tokens_are_refused_on_cloud_run() -> None:
    with pytest.raises(ValueError, match="K_SERVICE"):
        Settings(ai_provider="fake", k_service="ai-service", ai_service_token="x", tools_service_token="y")


async def test_outbound_id_token_is_fetched_once_and_sent_as_bearer() -> None:
    fetched: list[str] = []

    def fetch(audience: str) -> str:
        fetched.append(audience)
        return "id-token-1"

    auth = OutboundIdToken("https://api.example.test", fetch)
    for _ in range(2):
        request = httpx.Request("GET", "https://api.example.test/internal/catalog/schema")
        flow = auth.async_auth_flow(request)
        sent = await flow.__anext__()
        assert sent.headers["Authorization"] == "Bearer id-token-1"
    assert fetched == ["https://api.example.test"]
