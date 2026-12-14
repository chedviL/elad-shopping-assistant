"""The live Registry as the model sees it (search spec §4.3), read from .NET's CatalogSchemaSnapshot.

Python never reads the database: the snapshot comes from `GET /internal/catalog/schema` and is cached by its
`schemaVersion` (a content hash). A tool call answered with 409 schema_mismatch refreshes the cache once. Only
visible categories are published by .NET, so a hidden branch is never offered to the model.
"""

import asyncio
from dataclasses import dataclass, field
from typing import Any

from app.clients.dotnet_client import DotnetToolsClient

_SIZE_NOTES = {
    "clothing_alpha": "letter sizes (clothing, hats/gloves)",
    "clothing_eu": "numeric clothing sizes",
    "kids_eu": "children's clothing by body height in cm",
    "footwear_eu": "EU shoe sizes",
}
# Store identifiers a customer never asks for; a shown product is referred to through get_products.
_INTERNAL_FIELDS = frozenset({"sku", "product_slug"})


@dataclass(frozen=True)
class AttributeLabel:
    label: str  # Hebrew label of the attribute
    values: dict[str, str]  # allowed value code -> Hebrew label
    data_type: str


@dataclass(frozen=True)
class CatalogContext:
    schema_version: str
    text: str  # compact, deterministic text for the system prompt (no products, no SKUs)
    # Hebrew color name -> Hebrew name of its family, from the store's color table (search decision S5).
    color_families: dict[str, str] = field(default_factory=dict)
    attributes: dict[str, AttributeLabel] = field(default_factory=dict)  # Registry key -> Hebrew labels


def color_families(snapshot: dict[str, Any]) -> dict[str, str]:
    names = {c["code"]: c["nameHe"] for c in snapshot["colors"]}
    return {c["nameHe"]: names.get(c["family"], c["family"]) for c in snapshot["colors"]}


def attribute_labels(snapshot: dict[str, Any]) -> dict[str, AttributeLabel]:
    return {
        a["key"]: AttributeLabel(
            a["labelHe"], {v["value"]: v["labelHe"] for v in a.get("allowedValues") or []}, a["dataType"]
        )
        for a in snapshot["attributes"]
    }


def render(snapshot: dict[str, Any]) -> str:
    out = [
        "## Categories (code: Hebrew name). A category includes its sub-categories; attributes are inherited."
    ]
    categories = snapshot["categories"]
    by_code = {c["code"]: c for c in categories}
    children: dict[str | None, list[dict]] = {}
    for c in categories:  # .NET orders them by display order
        children.setdefault(c["parentCode"], []).append(c)

    def walk(parent: str | None, depth: int) -> None:
        for c in children.get(parent, []):
            inherited = set(by_code[parent]["attributeKeys"]) if parent in by_code else set()
            own = [k for k in c["attributeKeys"] if k not in inherited]
            extra = []
            if c["sizeSystems"] and (
                parent not in by_code or c["sizeSystems"] != by_code[parent]["sizeSystems"]
            ):
                extra.append("sizes: " + ", ".join(c["sizeSystems"]))
            if own:
                extra.append("attributes: " + ", ".join(own))
            suffix = f"  [{'; '.join(extra)}]" if extra else ""
            out.append(f"{'  ' * depth}- {c['code']}: {c['nameHe']}{suffix}")
            walk(c["code"], depth + 1)

    walk(None, 0)
    out.append("Categories under 'collections' are discovery collections (a product may also belong to one).")

    out.append("\n## Colors (code=Hebrew; family in parentheses)")
    out.append(", ".join(f"{c['code']}={c['nameHe']} ({c['family']})" for c in snapshot["colors"]))

    out.append("\n## Sizes (value format system:label)")
    for s in snapshot["sizeSystems"]:
        out.append(f"- {s['system']} ({_SIZE_NOTES.get(s['system'], '')}): {', '.join(s['labels'])}")

    out.append("\n## Product attributes (key, type, unit, Hebrew label [synonyms]: allowed values)")
    for a in snapshot["attributes"]:
        if not a["filterable"]:
            continue
        unit = f", unit {a['unit']}" if a["unit"] else ""
        synonyms = f" [{', '.join(a['synonyms'])}]" if a["synonyms"] else ""
        values = ""
        if a["allowedValues"]:
            values = ": " + ", ".join(f"{v['value']}={v['labelHe']}" for v in a["allowedValues"])
        out.append(f"- {a['key']} ({a['dataType']}{unit}) {a['labelHe']}{synonyms}{values}")

    out.append("\n## Derived capabilities (field capability.<key>)")
    for cap in snapshot["capabilities"]:
        out.append(f"- {cap['key']} (operators {', '.join(cap['operators'])}): {cap['meaning']}")
    core = [f for f in snapshot.get("coreFields", []) if f["field"] not in _INTERNAL_FIELDS]
    if core:
        # Published by .NET from the same table it validates with, so the model is offered exactly what the
        # server accepts (operators included) and nothing it would reject.
        out.append("\n## Core fields (field: operators; scope sku = must hold for the same SKU)")
        for f in core:
            out.append(f"- {f['field']}: {', '.join(f['operators'])}; scope {f['scope']}; {f['valueFormat']}")
    if snapshot.get("sortOptions"):
        out.append("Sort options (options.sortBy): " + ", ".join(snapshot["sortOptions"]))
    return "\n".join(out)


class CatalogSchemaCache:
    """One cached snapshot per process. Refreshed only on a cache miss or a reported schema mismatch."""

    def __init__(self, client: DotnetToolsClient) -> None:
        self._client = client
        self._context: CatalogContext | None = None
        self._lock = asyncio.Lock()

    async def get(self, correlation_id: str, *, refresh: bool = False) -> CatalogContext:
        async with self._lock:
            if self._context is None or refresh:
                snapshot = await self._client.catalog_schema(correlation_id)
                self._context = CatalogContext(
                    snapshot["schemaVersion"],
                    render(snapshot),
                    color_families(snapshot),
                    attribute_labels(snapshot),
                )
            return self._context
