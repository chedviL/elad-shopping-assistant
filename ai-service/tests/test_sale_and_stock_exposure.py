"""G8 F1: the sale and stock fields .NET supports are offered to the model; each SKU says if on sale."""

from typing import Any

from app.chat.catalog import render
from app.chat.facts import FactBook
from app.chat.projection import _variant
from tests.test_chat_orchestrator import SNAPSHOT

CORE_FIELDS = [  # as .NET publishes SearchFields.CoreFields in the schema snapshot
    {"field": "effective_price", "scope": "sku", "operators": ["eq", "lt", "lte", "gt", "gte"],
     "valueFormat": "ILS decimal string, at most 2 decimals; sale price when present"},
    {"field": "on_sale", "scope": "sku", "operators": ["eq"], "valueFormat": "true | false"},
    {"field": "quantity", "scope": "sku", "operators": ["eq"],
     "valueFormat": "integer units required from the same SKU (1-100)"},
    {"field": "sku", "scope": "sku", "operators": ["eq", "in"], "valueFormat": "exact SKU code"},
    {"field": "product_slug", "scope": "product", "operators": ["eq", "in"],
     "valueFormat": "exact product slug"},
]  # fmt: skip


def test_the_catalog_text_offers_the_core_fields_the_server_publishes_with_their_real_operators() -> None:
    text = render(
        {**SNAPSHOT, "coreFields": CORE_FIELDS, "sortOptions": ["relevance", "price_asc", "price_desc"]}
    )
    assert "- on_sale: eq; scope sku; true | false" in text
    assert "- quantity: eq; scope sku; integer units required from the same SKU (1-100)" in text
    assert "- effective_price: eq, lt, lte, gt, gte; scope sku;" in text
    assert "Sort options (options.sortBy): relevance, price_asc, price_desc" in text
    # Internal identifiers are not offered as something a customer asks for.
    assert "- sku:" not in text and "- product_slug:" not in text


def test_an_older_snapshot_without_core_fields_still_renders() -> None:
    assert "Core fields" not in render(SNAPSHOT)


def _sku(price: str, sale: str | None) -> dict[str, Any]:
    return {"variantId": "11", "sku": "S-1", "colorNameHe": "לבן",
            "size": {"system": "footwear_eu", "label": "38"},
            "price": price, "salePrice": sale, "effectivePrice": sale or price, "stockQuantity": 4,
            "availability": "available"}  # fmt: skip


def test_every_sku_states_whether_it_is_on_sale_by_the_same_rule_as_the_server() -> None:
    book = FactBook()
    on_sale = _variant(_sku("359.90", "279.90"), "c1.v1", "c1", "1", book)
    assert on_sale["onSale"] is True and on_sale["regularPrice"] == "359.90" and on_sale["price"] == "279.90"
    regular = _variant(_sku("199.90", None), "c2.v1", "c2", "2", book)
    assert regular["onSale"] is False and "regularPrice" not in regular
    # A "sale" price that is not below the regular price is not a sale (.NET: SalePrice < Price).
    assert _variant(_sku("199.90", "199.90"), "c3.v1", "c3", "3", book)["onSale"] is False
