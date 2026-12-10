"""Deterministic stub tool results built from REAL R2.2 catalog rows (spec §6.7: stub business execution only).

This is not a search engine: each case names the products/SKUs its stub returns. Values (names, prices, stock)
are read from catalog-products-r2.2.json, so the model sees realistic data.
"""

import json
from decimal import Decimal
from functools import lru_cache
from pathlib import Path

from evals.g0_contract.registry import REPO_ROOT

DEFAULT_CATALOG = REPO_ROOT / "catalog-data" / "releases" / "r2.2" / "catalog-products-r2.2.json"


@lru_cache
def _products(path: Path = DEFAULT_CATALOG) -> dict[str, dict]:
    data = json.loads(path.read_text(encoding="utf-8"))
    return {p["slug"]: p for p in data["products"]}


def _money(value: float | None) -> str | None:
    return None if value is None else f"{Decimal(str(value)):.2f}"


def product_card(slug: str, sku: str, ref: str) -> dict:
    product = _products()[slug]
    variant = next(v for v in product["variants"] if v["sku"] == sku)
    effective = variant["salePrice"] if variant["salePrice"] is not None else variant["price"]
    size = f"{variant['sizeSystem']}:{variant['sizeLabel']}" if variant["sizeLabel"] else None
    return {
        "ref": ref,
        "nameHe": product["nameHe"],
        "category": product["primaryCategorySlug"],
        "variant": {"sku": sku, "color": variant["colorCode"], "size": size,
                    "price": _money(variant["price"]), "salePrice": _money(variant["salePrice"]),
                    "effectivePrice": _money(effective), "stockQuantity": variant["stockQuantity"],
                    "availability": "available" if variant["stockQuantity"] > 0 else "out_of_stock"},
        "attributes": product["attributes"],
    }


def search_result(items: list[tuple[str, str]], eligible: int | None = None) -> dict:
    products = [product_card(slug, sku, f"p{i}") for i, (slug, sku) in enumerate(items, start=1)]
    return {
        "status": "success" if products else "no_matches",
        "coverage": {"eligibleProductCount": eligible if eligible is not None else len(products),
                     "returnedCount": len(products)},
        "products": products,
    }


def no_matches() -> dict:
    return {"status": "no_matches", "coverage": {"eligibleProductCount": 0, "returnedCount": 0}, "products": []}


def validation_error(code: str, field: str, message: str) -> dict:
    return {"status": "validation_error", "error": {"code": code, "field": field, "message": message,
                                                    "recoverable": True}}


def displayed(items: list[tuple[str, str]]) -> list[dict]:
    """displayedProducts for the conversation context: what the customer already saw, in order."""
    out = []
    for position, (slug, sku) in enumerate(items, start=1):
        card = product_card(slug, sku, f"d{position}")
        out.append({"position": position, "ref": card["ref"], "nameHe": card["nameHe"],
                    "color": card["variant"]["color"], "effectivePrice": card["variant"]["effectivePrice"]})
    return out


def prices_in(result: dict) -> set[Decimal]:
    """Every money value the model was given — used to detect invented prices in its answer."""
    found: set[Decimal] = set()
    for p in result.get("products", []):
        for key in ("price", "salePrice", "effectivePrice"):
            if p["variant"].get(key):
                found.add(Decimal(p["variant"][key]))
    return found
