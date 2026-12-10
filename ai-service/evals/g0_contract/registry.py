"""The real catalog Registry (contract v2.1) as the model sees it, plus lookups for validation.

Source: catalog-data/registry/contract-2.1/catalog-registry.json — generated from the contract and identical
to what was imported into shopping_demo (U-12). In the product this comes from .NET (`/internal/catalog/schema`,
not built yet); Python never reads the DB.
"""

import json
from dataclasses import dataclass
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
DEFAULT_REGISTRY = REPO_ROOT / "catalog-data" / "registry" / "contract-2.1" / "catalog-registry.json"


@dataclass(frozen=True)
class Registry:
    raw: dict
    categories: dict[str, dict]  # publicly visible only (inactive subtrees removed)
    colors: dict[str, dict]
    color_families: set[str]
    sizes: set[str]  # "system:label"
    size_systems: set[str]
    attributes: dict[str, dict]

    @property
    def schema_version(self) -> str:
        return "contract-2.1"


def load_registry(path: Path = DEFAULT_REGISTRY) -> Registry:
    raw = json.loads(path.read_text(encoding="utf-8"))
    by_slug = {c["slug"]: c for c in raw["categories"]}

    def visible(slug: str) -> bool:
        while slug:
            category = by_slug[slug]
            if not category["isActive"]:
                return False
            slug = category["parentSlug"]
        return True

    return Registry(
        raw=raw,
        categories={s: c for s, c in by_slug.items() if visible(s)},
        colors={c["code"]: c for c in raw["colors"]},
        color_families={c["colorFamily"] for c in raw["colors"]},
        sizes={f"{s['sizeSystem']}:{s['label']}" for s in raw["sizes"]},
        size_systems={s["sizeSystem"] for s in raw["sizes"]},
        attributes={a["key"]: a for a in raw["attributeDefinitions"]},
    )


def _category_lines(registry: Registry) -> list[str]:
    children: dict[str | None, list[dict]] = {}
    for category in registry.categories.values():
        children.setdefault(category["parentSlug"], []).append(category)

    lines: list[str] = []

    def walk(parent: str | None, depth: int) -> None:
        for c in sorted(children.get(parent, []), key=lambda c: c["displayOrder"]):
            extra = []
            if c["allowedSizeSystems"]:
                extra.append("sizes: " + ", ".join(c["allowedSizeSystems"]))
            attrs = [a["key"] for a in (c["attributes"] or [])]
            if attrs:
                extra.append("attributes: " + ", ".join(attrs))
            suffix = f"  [{'; '.join(extra)}]" if extra else ""
            lines.append(f"{'  ' * depth}- {c['slug']}: {c['nameHe']}{suffix}")
            walk(c["slug"], depth + 1)

    walk(None, 0)
    return lines


def catalog_context(registry: Registry) -> str:
    """Compact, deterministic text of the Registry for the system prompt (no products, no SKUs)."""
    out = ["## Categories (code: Hebrew name). A category includes its sub-categories; attributes are inherited."]
    out += _category_lines(registry)
    out.append("Categories under 'collections' are discovery collections (a product may also belong to one).")

    out.append("\n## Colors (code=Hebrew; family in parentheses)")
    out.append(", ".join(f"{c['code']}={c['nameHe']} ({c['colorFamily']})" for c in registry.colors.values()))

    out.append("\n## Sizes (value format system:label)")
    by_system: dict[str, list[str]] = {}
    for s in sorted(registry.raw["sizes"], key=lambda s: s["sortOrder"]):
        by_system.setdefault(s["sizeSystem"], []).append(s["label"])
    notes = {
        "clothing_alpha": "letter sizes (clothing, hats/gloves)",
        "clothing_eu": "numeric clothing sizes",
        "kids_eu": "children's clothing by body height in cm",
        "footwear_eu": "EU shoe sizes",
    }
    for system, labels in by_system.items():
        out.append(f"- {system} ({notes.get(system, '')}): {', '.join(labels)}")

    out.append("\n## Product attributes (key, type, unit, Hebrew label: allowed values)")
    for a in registry.attributes.values():
        if not a["isFilterable"]:
            continue
        unit = f", unit {a['unit']}" if a["unit"] else ""
        values = ""
        if a["allowedValues"]:
            values = ": " + ", ".join(f"{v['value']}={v['labelHe']}" for v in a["allowedValues"])
        out.append(f"- {a['key']} ({a['dataType']}{unit}) {a['labelHe']} — {a['description']}{values}")
    return "\n".join(out)
