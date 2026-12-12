"""Google-signed ID tokens between the Cloud Run services (SERVICE_AUTH_MODE=google).

Inbound: the token .NET presents is verified with Google's public keys (signature, issuer, audience =
this service's
URL, expiry) and its verified email must be the .NET service account. A verified token is remembered until it
expires, so Google's keys are not fetched on every request.
Outbound: a token for the .NET URL is fetched from the metadata server for this service's own account,
cached for
50 minutes (tokens live one hour). No key material exists in configuration.
"""

import asyncio
import hashlib
import time
from collections.abc import AsyncGenerator, Callable
from typing import Any

import httpx

_ISSUERS = {"https://accounts.google.com", "accounts.google.com"}
_OUTBOUND_LIFETIME = 50 * 60


def _google_verify(token: str, audience: str) -> dict[str, Any]:
    from google.auth.transport.requests import Request
    from google.oauth2 import id_token

    return id_token.verify_oauth2_token(token, Request(), audience)


def _google_fetch(audience: str) -> str:
    from google.auth.transport.requests import Request
    from google.oauth2 import id_token

    return id_token.fetch_id_token(Request(), audience)


class InboundVerifier:
    def __init__(
        self,
        audience: str,
        allowed_caller: str,
        verify: Callable[[str, str], dict[str, Any]] = _google_verify,
    ) -> None:
        self._audience = audience
        self._caller = allowed_caller.lower()
        self._verify = verify
        self._verified: dict[str, float] = {}  # sha256(token) -> expiry

    async def is_allowed(self, token: str) -> bool:
        key = hashlib.sha256(token.encode()).hexdigest()
        now = time.time()
        if self._verified.get(key, 0) > now:
            return True
        try:
            claims = await asyncio.to_thread(self._verify, token, self._audience)
        except Exception:  # noqa: BLE001 - any verification failure is a rejection, never a crash
            return False
        ok = (
            claims.get("iss") in _ISSUERS
            and str(claims.get("email", "")).lower() == self._caller
            and claims.get("email_verified") is True
        )
        if ok:
            self._verified = {k: v for k, v in self._verified.items() if v > now}  # drop expired entries
            self._verified[key] = float(claims.get("exp", now))
        return ok


class OutboundIdToken(httpx.Auth):
    def __init__(self, audience: str, fetch: Callable[[str], str] = _google_fetch) -> None:
        self._audience = audience
        self._fetch = fetch
        self._token: str | None = None
        self._expires = 0.0
        self._lock = asyncio.Lock()

    async def async_auth_flow(self, request: httpx.Request) -> AsyncGenerator[httpx.Request, httpx.Response]:
        request.headers["Authorization"] = f"Bearer {await self._current()}"
        yield request

    async def _current(self) -> str:
        async with self._lock:
            if self._token is None or time.time() >= self._expires:
                self._token = await asyncio.to_thread(self._fetch, self._audience)
                self._expires = time.time() + _OUTBOUND_LIFETIME
            return self._token
