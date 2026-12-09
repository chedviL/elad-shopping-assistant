"""Inbound service authentication for /internal routes (only .NET may call them)."""

import hmac
import re
import uuid

from fastapi import Header, HTTPException, Request, status

_BEARER = "Bearer "
_SAFE_ID = re.compile(r"^[A-Za-z0-9-]{1,64}$")


def require_service_token(request: Request, authorization: str | None = Header(default=None)) -> None:
    """LOCAL DEV ONLY: static bearer token from .env. Fails closed when no token is configured.

    In GCP, Cloud Run IAM (invoker permission + Google-signed ID token) protects this service instead.
    """
    expected = request.app.state.settings.ai_service_token.get_secret_value()
    if not expected or not authorization or not authorization.startswith(_BEARER):
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, detail="unauthorized")
    presented = authorization[len(_BEARER) :].strip()
    # Constant-time comparison so timing does not reveal partial matches.
    if not hmac.compare_digest(presented.encode(), expected.encode()):
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, detail="unauthorized")


def correlation_id(x_correlation_id: str | None = Header(default=None)) -> str:
    """Reuse .NET's correlation id when it is safe to log; otherwise create one."""
    if x_correlation_id and _SAFE_ID.match(x_correlation_id):
        return x_correlation_id
    return uuid.uuid4().hex
