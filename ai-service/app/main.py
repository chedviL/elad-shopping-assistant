"""FastAPI entry point (app factory). Run locally: `uv run uvicorn --factory app.main:create_app --port 8000`.

There is no module-level app instance on purpose: importing this module has no side effects and needs no
configuration; settings are read (and validated) only when the server actually starts.
"""

import logging
from collections.abc import AsyncIterator
from contextlib import asynccontextmanager

import truststore
from fastapi import FastAPI

from app.api.routes import internal, public
from app.chat.catalog import CatalogSchemaCache
from app.chat.orchestrator import ChatOrchestrator
from app.clients.dotnet_client import DotnetToolsClient, create_http_client
from app.core.config import Settings, get_settings
from app.core.google_identity import InboundVerifier, OutboundIdToken
from app.orchestration.skeleton_flow import Deps
from app.providers.base import EmbeddingProvider, LlmProvider
from app.providers.factory import create_providers

# Verify TLS against the OS trust store (works behind TLS-inspecting proxies; standard elsewhere).
truststore.inject_into_ssl()

logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(name)s: %(message)s")


def create_app(
    settings: Settings | None = None,
    llm: LlmProvider | None = None,
    embedder: EmbeddingProvider | None = None,
) -> FastAPI:
    """App factory: tests inject settings and fake providers; production builds them from env."""
    settings = settings or get_settings()
    if llm is None or embedder is None:
        llm, embedder = create_providers(settings)

    @asynccontextmanager
    async def lifespan(app: FastAPI) -> AsyncIterator[None]:
        # One pooled HTTP client for all .NET calls, closed cleanly on shutdown.
        google = settings.service_auth_mode == "google"
        http = create_http_client(
            settings.dotnet_base_url,
            settings.tools_service_token.get_secret_value(),
            settings.dotnet_timeout_seconds,
            auth=OutboundIdToken(settings.dotnet_base_url) if google else None,
        )
        dotnet = DotnetToolsClient(http)
        app.state.deps = Deps(settings=settings, llm=llm, embedder=embedder, dotnet=dotnet)
        app.state.chat = ChatOrchestrator(settings, llm, embedder, dotnet, CatalogSchemaCache(dotnet))
        logging.getLogger(__name__).info(
            "AI service ready: llm=%s/%s embedding=%s/%s", llm.name, llm.model, embedder.name, embedder.model
        )
        try:
            yield
        finally:
            await http.aclose()

    app = FastAPI(title="Shopping AI service", lifespan=lifespan, docs_url=None, redoc_url=None)
    app.state.settings = settings
    if settings.service_auth_mode == "google":
        app.state.inbound_verifier = InboundVerifier(
            settings.service_auth_audience, settings.service_auth_allowed_caller
        )
    app.include_router(public)
    app.include_router(internal)
    return app
