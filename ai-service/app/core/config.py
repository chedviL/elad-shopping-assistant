"""Service configuration from environment variables (and the repo-root .env during local runs)."""

from functools import lru_cache
from pathlib import Path
from typing import Literal

from pydantic import Field, SecretStr, model_validator
from pydantic_settings import BaseSettings, SettingsConfigDict

_REPO_ROOT_ENV = Path(__file__).resolve().parents[3] / ".env"

# Providers this build knows. Adding one = implement the Protocols in app/providers/base.py,
# register a builder in app/providers/factory.py, and extend this Literal. No business logic changes.
AiProviderName = Literal["gemini", "fake"]

MAX_GEMINI_KEYS = 5


class Settings(BaseSettings):
    # Real environment variables always win over the .env file. In Docker there is no .env file.
    # hide_input_in_errors: a configuration error must never print raw values (tokens, keys) to logs.
    model_config = SettingsConfigDict(
        env_file=_REPO_ROOT_ENV, env_file_encoding="utf-8", extra="ignore", hide_input_in_errors=True
    )

    # --- Service-to-service (LOCAL DEV ONLY: static tokens; GCP uses Google-signed ID tokens) ---
    ai_service_token: SecretStr = SecretStr("")  # what .NET must present to us
    tools_service_token: SecretStr = SecretStr("")  # what we present to .NET's /internal tools

    # --- .NET tools ---
    dotnet_base_url: str = "http://localhost:5080"
    dotnet_timeout_seconds: float = Field(default=10.0, gt=0, le=60)

    # --- Model provider: chosen EXPLICITLY. No default and no silent fallback to Fake. ---
    ai_provider: AiProviderName

    # Gemini keys in priority order: KEY1 is the primary, KEY2..KEY5 are backups (one per Google Cloud
    # project). A backup is used only when a key/project is REJECTED (invalid, revoked, disabled) —
    # never to get around a quota limit. Logs name keys only by position ("key2"), never by value.
    gemini_api_key1: SecretStr = SecretStr("")
    gemini_api_key2: SecretStr = SecretStr("")
    gemini_api_key3: SecretStr = SecretStr("")
    gemini_api_key4: SecretStr = SecretStr("")
    gemini_api_key5: SecretStr = SecretStr("")
    gemini_model: str = "gemini-3.5-flash-lite"
    gemini_embedding_model: str = "gemini-embedding-2"
    embedding_dimensions: int = 768  # must match the .NET skeleton table: vector(768)

    # --- Gemini call limits (per operation: one generate_content or one embed_content) ---
    gemini_timeout_seconds: float = Field(default=15.0, gt=0, le=60)  # one HTTP attempt
    gemini_max_attempts: int = Field(default=3, ge=1, le=5)  # same key, transient failures only
    gemini_retry_budget_seconds: float = Field(default=20.0, gt=0, le=60)  # no new attempt/wait past this
    gemini_backoff_initial_seconds: float = Field(default=0.5, gt=0, le=5)
    gemini_backoff_max_seconds: float = Field(default=4.0, gt=0, le=30)
    gemini_rejected_key_cooldown_seconds: float = Field(default=600.0, ge=0, le=86400)

    # --- Orchestration budget (per request) ---
    max_tool_rounds: int = Field(default=2, ge=1, le=6)
    max_tool_calls_per_round: int = Field(default=3, ge=1, le=6)

    def gemini_keys(self) -> list[tuple[str, str]]:
        """Configured keys as (logical label, secret value), in priority order. Gaps are allowed."""
        keys = []
        for i in range(1, MAX_GEMINI_KEYS + 1):
            value = getattr(self, f"gemini_api_key{i}").get_secret_value().strip()
            if value:
                keys.append((f"key{i}", value))
        return keys

    @model_validator(mode="after")
    def _provider_is_usable(self) -> "Settings":
        # Fail at startup, not on the first user request, and never fall back to Fake silently.
        if self.ai_provider == "gemini" and not self.gemini_keys():
            raise ValueError("AI_PROVIDER=gemini requires at least GEMINI_API_KEY1")
        return self


@lru_cache
def get_settings() -> Settings:
    return Settings()  # type: ignore[call-arg]  # ai_provider comes from the environment
