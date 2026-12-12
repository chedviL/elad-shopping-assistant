"""Service configuration from environment variables (and the repo-root .env during local runs)."""

from functools import lru_cache
from pathlib import Path
from typing import Literal

from pydantic import Field, SecretStr, field_validator, model_validator
from pydantic_settings import BaseSettings, SettingsConfigDict

_REPO_ROOT_ENV = Path(__file__).resolve().parents[3] / ".env"

# Providers this build knows. Adding one = implement the Protocols in app/providers/base.py,
# register a builder in app/providers/factory.py, and extend this Literal. No business logic changes.
AiProviderName = Literal["gemini", "fake"]
# Chat-only providers (no embedding model): valid for LLM_PROVIDER, never for embeddings.
LlmProviderName = Literal["gemini", "anthropic", "fake"]

MAX_GEMINI_KEYS = 5


class Settings(BaseSettings):
    # Real environment variables always win over the .env file. In Docker there is no .env file.
    # hide_input_in_errors: a configuration error must never print raw values (tokens, keys) to logs.
    model_config = SettingsConfigDict(
        env_file=_REPO_ROOT_ENV, env_file_encoding="utf-8", extra="ignore", hide_input_in_errors=True
    )

    # --- Service-to-service ---
    # "static" = LOCAL DEV ONLY (the two tokens below). "google" = GCP: Google-signed ID tokens both ways
    # (inbound: audience = this service's URL, caller = the .NET service account; outbound: audience =
    # .NET URL).
    service_auth_mode: Literal["static", "google"] = "static"
    service_auth_audience: str = ""  # google: this service's own URL
    service_auth_allowed_caller: str = ""  # google: the .NET service account email
    k_service: str = ""  # set by Cloud Run itself: static tokens are refused there
    ai_service_token: SecretStr = SecretStr("")  # static: what .NET must present to us
    tools_service_token: SecretStr = SecretStr("")  # static: what we present to .NET's /internal tools

    # --- .NET tools ---
    dotnet_base_url: str = "http://localhost:5080"
    dotnet_timeout_seconds: float = Field(default=10.0, gt=0, le=60)

    # --- Model provider: chosen EXPLICITLY. No default and no silent fallback to Fake. ---
    ai_provider: AiProviderName
    # Optional per-role overrides (default: AI_PROVIDER). The chat model and the embedding model are separate
    # choices: switching the LLM must never change the embedding space, so it never forces a reindex.
    llm_provider: LlmProviderName | None = None
    embedding_provider: AiProviderName | None = None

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
    # Function Calling mode: "auto" (provider default) or "validated" (calls constrained to the declared
    # schema; free text still allowed). Measured in the G0 contract experiment (docs/PROGRESS.md, Phase 4).
    gemini_function_calling_mode: Literal["auto", "validated"] = "auto"

    # --- Anthropic (LLM only; embeddings stay with EMBEDDING_PROVIDER). One key; never logged. ---
    anthropic_api_key: SecretStr = SecretStr("")
    anthropic_model: str = "claude-sonnet-5-5"
    # Thinking stays adaptive; effort trades depth for latency/cost (low suits short chat-style turns).
    anthropic_effort: Literal["low", "medium", "high"] = "low"
    anthropic_max_tokens: int = Field(default=4096, ge=256, le=16000)
    anthropic_timeout_seconds: float = Field(default=30.0, gt=0, le=120)  # one HTTP attempt
    anthropic_max_retries: int = Field(default=2, ge=0, le=3)  # SDK retries: 429 honours retry-after
    # Strict tool use (arguments constrained to the schema): "all", "none" or comma-separated tool names.
    # The API caps the combined grammar of strict tools + the structured reply schema. Measured: all three
    # tools exceed it; two strict tools + the reply schema exceed it; search_products + reply schema fit.
    # Reply guarantee kept (roundtrip was the failing G0 metric); refine_search is validated server-side.
    anthropic_strict_tools: str = "search_products"

    # --- Gemini call limits (per operation: one generate_content or one embed_content) ---
    gemini_timeout_seconds: float = Field(default=15.0, gt=0, le=60)  # one HTTP attempt
    gemini_max_attempts: int = Field(default=3, ge=1, le=5)  # same key, transient failures only
    gemini_retry_budget_seconds: float = Field(default=20.0, gt=0, le=60)  # no new attempt/wait past this
    gemini_backoff_initial_seconds: float = Field(default=0.5, gt=0, le=5)
    gemini_backoff_max_seconds: float = Field(default=4.0, gt=0, le=30)
    gemini_rejected_key_cooldown_seconds: float = Field(default=600.0, ge=0, le=86400)

    # --- Orchestration budget (per request) ---
    max_tool_rounds: int = Field(default=2, ge=1, le=6)
    max_llm_calls: int = Field(default=4, ge=1, le=8)  # whole request (spec §18.2)
    max_tool_calls: int = Field(default=4, ge=1, le=12)  # executed tool calls, whole request
    max_tool_calls_per_round: int = Field(default=3, ge=1, le=6)

    # --- Chat turn deadline (spec §18.2; initial values, measured in G4). Each operation gets
    # min(its cap, time left before the deadline); no new model call starts after the deadline. ---
    chat_deadline_seconds: float = Field(default=25.0, gt=0, le=120)
    chat_llm_timeout_seconds: float = Field(default=15.0, gt=0, le=60)
    chat_embedding_timeout_seconds: float = Field(default=4.0, gt=0, le=30)
    chat_tool_timeout_seconds: float = Field(default=5.0, gt=0, le=30)
    # Candidates per search shown to the model (spec: 5 displayed items per group).
    chat_result_limit: int = Field(default=5, ge=1, le=20)

    @field_validator("llm_provider", "embedding_provider", mode="before")
    @classmethod
    def _blank_means_unset(cls, value: object) -> object:
        # `LLM_PROVIDER=` (empty, as in .env.example) means "use AI_PROVIDER", not an invalid name.
        return None if isinstance(value, str) and not value.strip() else value

    @property
    def effective_llm_provider(self) -> LlmProviderName:
        return self.llm_provider or self.ai_provider

    @property
    def effective_embedding_provider(self) -> AiProviderName:
        return self.embedding_provider or self.ai_provider

    def gemini_keys(self) -> list[tuple[str, str]]:
        """Configured keys as (logical label, secret value), in priority order. Gaps are allowed."""
        keys = []
        for i in range(1, MAX_GEMINI_KEYS + 1):
            value = getattr(self, f"gemini_api_key{i}").get_secret_value().strip()
            if value:
                keys.append((f"key{i}", value))
        return keys

    @model_validator(mode="after")
    def _service_auth_is_consistent(self) -> "Settings":
        if self.k_service.strip() and self.service_auth_mode != "google":
            raise ValueError("on Cloud Run (K_SERVICE is set) SERVICE_AUTH_MODE must be google")
        if self.service_auth_mode == "google":
            if not self.service_auth_audience.strip() or not self.service_auth_allowed_caller.strip():
                raise ValueError(
                    "SERVICE_AUTH_MODE=google requires SERVICE_AUTH_AUDIENCE and SERVICE_AUTH_ALLOWED_CALLER"
                )
            if self.ai_service_token.get_secret_value() or self.tools_service_token.get_secret_value():
                raise ValueError(
                    "static service tokens are development-only: leave them empty in google mode"
                )
        return self

    @model_validator(mode="after")
    def _provider_is_usable(self) -> "Settings":
        # Fail at startup, not on the first user request, and never fall back to Fake silently.
        anthropic_key = self.anthropic_api_key.get_secret_value().strip()
        if self.effective_llm_provider == "anthropic" and not anthropic_key:
            raise ValueError("LLM_PROVIDER=anthropic requires ANTHROPIC_API_KEY")
        uses_gemini = "gemini" in (self.effective_llm_provider, self.effective_embedding_provider)
        if uses_gemini and not self.gemini_keys():
            raise ValueError(
                "a gemini provider (AI/LLM/EMBEDDING_PROVIDER) requires at least GEMINI_API_KEY1"
            )
        return self


@lru_cache
def get_settings() -> Settings:
    return Settings()  # type: ignore[call-arg]  # ai_provider comes from the environment
