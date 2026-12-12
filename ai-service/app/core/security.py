"""Inbound service authentication for /internal routes (only .NET may call them)."""

import hmac
import re
import uuid

from fastapi import Header, HTTPException, Request, status

from app.core.context import correlation_id_var

_BEARER = "Bearer "
_SAFE_ID = re.compile(r"^[A-Za-z0-9-]{1,64}$")


async def require_service_token(request: Request, authorization: str | None = Header(default=None)) -> None:
    """Only .NET may call /internal routes. Fails closed.

    static (LOCAL DEV ONLY): the bearer token from .env. google (GCP): a Google-signed ID token whose
    verified email
    is the .NET service account (app/core/google_identity.py); Cloud Run IAM invoker permission is the
    outer layer.
    """
    settings = request.app.state.settings
    if not authorization or not authorization.startswith(_BEARER):
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, detail="unauthorized")
    presented = authorization[len(_BEARER) :].strip()
    if settings.service_auth_mode == "google":
        if not presented or not await request.app.state.inbound_verifier.is_allowed(presented):
            raise HTTPException(status.HTTP_401_UNAUTHORIZED, detail="unauthorized")
        return
    expected = settings.ai_service_token.get_secret_value()
    if not expected:
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, detail="unauthorized")
    # Constant-time comparison so timing does not reveal partial matches.
    if not hmac.compare_digest(presented.encode(), expected.encode()):
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, detail="unauthorized")


async def correlation_id(x_correlation_id: str | None = Header(default=None)) -> str:
    """Reuse .NET's correlation id when it is safe to log; otherwise create one.

    async on purpose: it then runs in the request's own task, so the context variable set here is
    visible to everything the endpoint awaits (a sync dependency would run in a worker thread).
    """
    cid = x_correlation_id if x_correlation_id and _SAFE_ID.match(x_correlation_id) else uuid.uuid4().hex
    correlation_id_var.set(cid)
    return cid
