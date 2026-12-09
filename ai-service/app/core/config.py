"""Service configuration from environment variables (and the repo-root .env during local runs)."""

from functools import lru_cache
from pathlib import Path
from typing import Literal

from pydantic import Field, SecretStr
from pydantic_settings import BaseSettings, SettingsConfigDict

_REPO_ROOT_ENV = Path(__file__).resolve().parents[3] / ".env"


class Settings(BaseSettings):
    # Real environment variables always win over the .env file. In Docker there is no .env file.
    model_config = SettingsConfigDict(env_file=_REPO_ROOT_ENV, env_file_encoding="utf-8", extra="ignore")

    # --- Service-to-service (LOCAL DEV ONLY: static tokens; GCP uses Google-signed ID tokens) ---
    ai_service_token: SecretStr = SecretStr("")  # what .NET must present to us
    tools_service_token: SecretStr = SecretStr("")  # what we present to .NET's /internal tools

    # --- .NET tools ---
    dotnet_base_url: str = "http://localhost:5080"
    dotnet_timeout_seconds: float = Field(default=10.0, gt=0, le=60)

    # --- Model provider ---
    # auto = Gemini when GEMINI_API_KEY is set, otherwise the deterministic Fake provider.
    llm_provider: Literal["auto", "gemini", "fake"] = "auto"
    gemini_api_key: SecretStr = SecretStr("")
    gemini_model: str = "gemini-3.5-flash-lite"
    gemini_embedding_model: str = "gemini-embedding-2"
    gemini_timeout_seconds: float = Field(default=30.0, gt=0, le=120)
    embedding_dimensions: int = 768  # must match the .NET skeleton table: vector(768)

    # --- Orchestration budget (per request) ---
    max_tool_rounds: int = Field(default=2, ge=1, le=6)
    max_tool_calls_per_round: int = Field(default=3, ge=1, le=6)

    def resolved_provider(self) -> Literal["gemini", "fake"]:
        if self.llm_provider == "auto":
            return "gemini" if self.gemini_api_key.get_secret_value() else "fake"
        return self.llm_provider


@lru_cache
def get_settings() -> Settings:
    return Settings()
