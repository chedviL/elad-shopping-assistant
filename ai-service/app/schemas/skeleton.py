"""TEMPORARY Phase 1 wire contracts (camelCase JSON, mirrored by C# records in Shopping.Application/Skeleton).

These prove the plumbing; they are not the final chat / search_products contracts.
"""

from typing import Any, Literal

from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel


class CamelModel(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True)


# ---- .NET → Python requests ----
class RunRequest(CamelModel):
    message: str = Field(min_length=1, max_length=2000)


# ---- Python → .NET responses ----
class Step(CamelModel):
    name: str
    status: Literal["ok", "error", "skipped"]
    duration_ms: float
    detail: str | None = None


class ToolCallRecord(CamelModel):
    name: str
    arguments: dict[str, Any]
    status: Literal["ok", "rejected", "error"]
    result: dict[str, Any] | None = None
    error: str | None = None


class NearestItem(CamelModel):
    id: int
    sku: str
    name_he: str
    distance: float


class NearestOutcome(CamelModel):
    status: Literal["ok", "error"]
    items: list[NearestItem] = []
    error: str | None = None


class RunResponse(CamelModel):
    correlation_id: str
    answer: str
    llm_provider: str
    llm_model: str
    llm_calls: int
    embedding_provider: str
    embedding_model: str
    tool_calls: list[ToolCallRecord]
    nearest: NearestOutcome
    steps: list[Step]


class StatusResponse(CamelModel):
    status: Literal["ok"]
    llm_provider: str
    llm_model: str
    embedding_provider: str
    embedding_model: str
    embedding_dimensions: int


class IndexResponse(CamelModel):
    embedding_model: str
    requested: int
    indexed: int


# ---- Data received from .NET ----
class IndexDocument(CamelModel):
    id: int
    text: str


class IndexDocuments(CamelModel):
    dimensions: int
    documents: list[IndexDocument]
