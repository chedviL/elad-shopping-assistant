"""What the answer may refer to in this turn (spec §17.3 bindings): products, SKUs, values and evidence.

Every ref the model can write in a draft is registered here by code when a tool result is projected, bound
to the exact product / SKU / field it came from. Validation only accepts refs from this book; nothing is
resolved from text.

Ref shapes (request-local):
  c1                     product (bound with its representative SKU)
  c1.v2                  one SKU of c1 (its color and size)
  c1.v2.price            effective price of that SKU        -> placeholder, filled by .NET
  c1.v2.regularPrice     regular price (only when on sale)  -> placeholder, filled by .NET
  c1.v2.stock            stock quantity                     -> placeholder, filled by .NET
  c1.<attribute>         a catalog attribute of c1 (e.g. c1.material)
  c1.description         the product description (evidence)
  count.eligible         number of products that met the conditions (from the same turn's search)
"""

from dataclasses import dataclass, field
from typing import Any

VALUE_FIELDS = {"price": "effective_price", "regularPrice": "regular_price", "stock": "stock_quantity"}


@dataclass(frozen=True)
class ProductEntry:
    ref: str
    product_id: str
    name: str
    match_class: str | None
    source: str  # "search" | "get_products"
    variants: dict[str, str]  # variant ref -> variant id
    attributes: frozenset[str]
    has_description: bool
    search_arguments: dict[str, Any] | None  # effective arguments of the search it came from


@dataclass(frozen=True)
class ValueEntry:
    ref: str
    product_ref: str
    product_id: str
    variant_id: str
    field: str  # effective_price | regular_price | stock_quantity
    seen: str  # value as the model saw it


@dataclass
class FactBook:
    products: dict[str, ProductEntry] = field(default_factory=dict)
    values: dict[str, ValueEntry] = field(default_factory=dict)
    counts: dict[str, int] = field(default_factory=dict)

    def owner(self, ref: str) -> str | None:
        """Product ref a fact/evidence/value/variant ref belongs to (None if unknown)."""
        head = ref.split(".", 1)[0]
        if head not in self.products:
            return None
        product = self.products[head]
        if ref == head or ref in product.variants or ref in self.values:
            return head
        rest = ref[len(head) + 1 :]
        if rest == "description" and product.has_description:
            return head
        if rest in product.attributes:
            return head
        # c1.v2.color / c1.v2.size: identity facts of a SKU
        variant, _, attr = ref.rpartition(".")
        if variant in product.variants and attr in ("color", "size"):
            return head
        return None

    def is_known(self, ref: str) -> bool:
        return ref in self.counts or self.owner(ref) is not None
