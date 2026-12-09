from collections.abc import Iterator

import pytest
import respx
from fastapi.testclient import TestClient

from app.core.config import Settings
from app.main import create_app
from app.providers.base import EmbeddingProvider, LlmProvider
from app.providers.fake import FakeEmbedder, FakeLlm

DOTNET = "http://dotnet.test"
INBOUND_TOKEN = "inbound-test-token"  # .NET → Python
TOOLS_TOKEN = "tools-test-token"  # Python → .NET
AUTH = {"Authorization": f"Bearer {INBOUND_TOKEN}"}


def make_settings(**overrides) -> Settings:
    values = dict(
        ai_service_token=INBOUND_TOKEN,
        tools_service_token=TOOLS_TOKEN,
        dotnet_base_url=DOTNET,
        llm_provider="fake",
    )
    values.update(overrides)
    return Settings(_env_file=None, **values)  # never read the developer's real .env in tests


@pytest.fixture
def dotnet() -> Iterator[respx.MockRouter]:
    """Mocks every HTTP call to .NET; unexpected calls fail the test."""
    with respx.mock(base_url=DOTNET, assert_all_called=False) as router:
        yield router


def client_for(
    llm: LlmProvider | None = None, embedder: EmbeddingProvider | None = None, **settings
) -> TestClient:
    settings_obj = make_settings(**settings)
    app = create_app(
        settings_obj, llm or FakeLlm(), embedder or FakeEmbedder(settings_obj.embedding_dimensions)
    )
    return TestClient(app)


@pytest.fixture
def client() -> Iterator[TestClient]:
    with client_for() as c:
        yield c
