"""HTTP client for the .NET internal tools. Python never touches the database; it asks .NET."""

from typing import Any

import httpx

from app.schemas.skeleton import IndexDocuments, NearestItem


class DotnetToolError(Exception):
    """A .NET tool call failed. Distinct from 'no results' — a failure is never an empty answer."""

    def __init__(
        self,
        message: str,
        status_code: int | None = None,
        code: str | None = None,
        path: str | None = None,
        title: str | None = None,
        errors: dict[str, Any] | None = None,
    ) -> None:
        super().__init__(message)
        self.status_code = status_code
        self.code = code
        self.path = path  # JSON path of the offending argument (422), when .NET reports one
        self.title = title  # the business validation message written by .NET (never a stack trace)
        self.errors = errors  # ASP.NET shape errors: JSON path -> messages (400 without a business code)


def create_http_client(
    base_url: str, tools_token: str, timeout_seconds: float, auth: httpx.Auth | None = None
) -> httpx.AsyncClient:
    """One pooled client for the app lifetime (created in the FastAPI lifespan).

    Static token (local dev) or a Google ID token per request (GCP, `auth`)."""
    headers = {"Authorization": f"Bearer {tools_token}"} if tools_token and auth is None else {}
    return httpx.AsyncClient(
        base_url=base_url,
        headers=headers,
        auth=auth,
        timeout=httpx.Timeout(timeout_seconds, connect=3.0),
    )


class DotnetToolsClient:
    def __init__(self, http: httpx.AsyncClient) -> None:
        self._http = http

    async def lookup_sku(self, sku: str, correlation_id: str) -> dict[str, Any]:
        return await self._send(
            "POST", "/internal/tools/skeleton/lookup-sku", correlation_id, json={"sku": sku}
        )

    async def nearest(
        self, vector: list[float], model: str, limit: int, correlation_id: str
    ) -> list[NearestItem]:
        body = {"embedding": vector, "model": model, "limit": limit}
        data = await self._send("POST", "/internal/tools/skeleton/nearest", correlation_id, json=body)
        return [NearestItem.model_validate(item) for item in data["items"]]

    async def list_index_documents(self, model: str, correlation_id: str) -> IndexDocuments:
        data = await self._send(
            "GET", "/internal/index/skeleton/documents", correlation_id, params={"model": model}
        )
        return IndexDocuments.model_validate(data)

    async def save_embedding(
        self, item_id: int, vector: list[float], model: str, correlation_id: str
    ) -> None:
        await self._send(
            "PUT",
            f"/internal/index/skeleton/documents/{item_id}/embedding",
            correlation_id,
            json={"embedding": vector, "model": model},
        )

    # --- Catalog semantic index (spec §11.1): .NET lists, Python embeds, .NET stores with compare-and-set ---

    async def list_pending_documents(
        self, space: dict[str, Any], limit: int, include_failed: bool, correlation_id: str
    ) -> dict[str, Any]:
        params = {**space, "limit": limit, "includeFailed": str(include_failed).lower()}
        return await self._send("GET", "/internal/index/documents", correlation_id, params=params)

    async def save_document_embedding(
        self,
        product_id: int,
        content_hash: str,
        builder_version: str,
        space: dict[str, Any],
        vector: list[float],
        correlation_id: str,
    ) -> None:
        body = {"contentHash": content_hash, "builderVersion": builder_version, **space, "embedding": vector}
        await self._send(
            "PUT", f"/internal/index/documents/{product_id}/embedding", correlation_id, json=body
        )

    async def mark_document_failed(
        self, product_id: int, content_hash: str, builder_version: str, reason: str, correlation_id: str
    ) -> None:
        body = {"contentHash": content_hash, "builderVersion": builder_version, "reason": reason}
        await self._send("POST", f"/internal/index/documents/{product_id}/failed", correlation_id, json=body)

    async def index_coverage(self, correlation_id: str) -> dict[str, Any]:
        return await self._send("GET", "/internal/index/coverage", correlation_id)

    # --- Search tools (spec §6.5): prepare says what to embed; search executes (with the query vector, if
    # any) ---

    async def prepare_search(self, envelope: dict[str, Any], correlation_id: str) -> dict[str, Any]:
        return await self._send("POST", "/internal/tools/search/prepare", correlation_id, json=envelope)

    async def search(self, envelope: dict[str, Any], correlation_id: str) -> dict[str, Any]:
        return await self._send("POST", "/internal/tools/search", correlation_id, json=envelope)

    async def get_products(self, envelope: dict[str, Any], correlation_id: str) -> dict[str, Any]:
        return await self._send("POST", "/internal/tools/get-products", correlation_id, json=envelope)

    async def finalize(self, envelope: dict[str, Any], correlation_id: str) -> dict[str, Any]:
        return await self._send("POST", "/internal/tools/finalize", correlation_id, json=envelope)

    async def catalog_schema(self, correlation_id: str) -> dict[str, Any]:
        return await self._send("GET", "/internal/catalog/schema", correlation_id)

    async def _send(self, method: str, path: str, correlation_id: str, **kwargs: Any) -> Any:
        try:
            response = await self._http.request(
                method, path, headers={"X-Correlation-Id": correlation_id}, **kwargs
            )
        except httpx.TimeoutException as ex:
            raise DotnetToolError(f".NET call timed out: {path}") from ex
        except httpx.HTTPError as ex:
            raise DotnetToolError(f".NET unreachable: {path}") from ex

        if response.status_code >= 400:
            problem: dict[str, Any] = {}
            if response.headers.get("content-type", "").startswith("application/problem+json"):
                problem = response.json()
            raise DotnetToolError(
                f".NET returned {response.status_code} for {path}",
                response.status_code,
                problem.get("code"),
                problem.get("path"),
                problem.get("title"),
                problem.get("errors") if isinstance(problem.get("errors"), dict) else None,
            )

        return response.json() if response.content else None
