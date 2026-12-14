"""What the model receives from a real tool result (search spec §13.4), and request-local references.

The model gets compact facts and refs (c1, c2, ...), never raw database ids as authority. Each ref is bound
in code to the exact product/variant of the result it came from; get_products resolves refs and positions
only through this book or the trusted displayed products, never from an id the model wrote.
"""

from dataclasses import dataclass
from decimal import Decimal
from typing import Any

from app.chat.facts import VALUE_FIELDS, FactBook, ProductEntry, ValueEntry, VariantEntry, numbers_in
from app.chat.schemas import DisplayedProduct, ProductCard

_MAX_VARIANTS_SEARCH = 4
# Every active SKU of a product (catalog max is 12; .NET caps the list at 20), so "what colors/sizes?" is
# answered from the whole product, never from a cut list presented as complete.
_MAX_VARIANTS_GET = 20
_MAX_DESCRIPTION = 600


@dataclass(frozen=True)
class BoundRef:
    product_id: str
    variant_id: str | None
    origin: str  # "presented" (displayed earlier) | "current_tool_result"
    position: int | None = None
    source_message_id: str | None = None


class RefBook:
    def __init__(self, displayed: list[DisplayedProduct]) -> None:
        self._displayed = sorted(displayed, key=lambda d: d.position)
        self._refs: dict[str, BoundRef] = {
            d.ref: BoundRef(d.product_id, d.variant_id, "presented", d.position, d.message_id)
            for d in displayed
        }
        self._next = 1

    def issue(self, product_id: str, variant_id: str | None) -> str:
        ref = f"c{self._next}"
        self._next += 1
        self._refs[ref] = BoundRef(product_id, variant_id, "current_tool_result")
        return ref

    def issue_variant(self, product_ref: str, index: int, product_id: str, variant_id: str) -> str:
        ref = f"{product_ref}.v{index}"
        self._refs[ref] = BoundRef(product_id, variant_id, "current_tool_result")
        return ref

    def resolve(self, kind: str, value: str) -> BoundRef | None:
        """None = cannot be resolved safely (the caller reports ambiguous_reference; nothing is guessed)."""
        if kind == "previous_ref":
            return self._refs.get(value.strip())
        if kind == "position":
            try:
                position = int(value.strip())
            except ValueError:
                return None
            matches = [d for d in self._displayed if d.position == position]
            if len(matches) != 1:
                return None
            d = matches[0]
            return BoundRef(d.product_id, d.variant_id, "presented", d.position, d.message_id)
        return None


def _value(typed: dict[str, Any] | None) -> Any:
    if not typed:
        return None
    kind, value = typed.get("kind"), typed.get("value")
    if kind == "size":
        return f"{value['system']}:{value['label']}"
    if kind == "sizes":
        return [f"{v['system']}:{v['label']}" for v in value]
    return value


def _requirement(r: dict[str, Any]) -> dict[str, Any]:
    return {
        "quote": r["source"]["quote"],
        "field": r["key"],
        "operator": r["operator"],
        "value": _value(r["value"]),
        "importance": r["importance"],
    }


def _variant(
    v: dict[str, Any], ref: str, product_ref: str, product_id: str, book: FactBook
) -> dict[str, Any]:
    """One SKU as the model sees it, with its value refs registered for placeholders."""
    out: dict[str, Any] = {"ref": ref, "color": v.get("colorNameHe") or v.get("colorCode")}
    if v.get("size"):
        out["size"] = v["size"]["label"]
    book.variants[ref] = VariantEntry(
        ref, product_ref, v["variantId"], v.get("sku"), out["color"], out.get("size")
    )
    book.data_numbers |= numbers_in(out.get("size"))
    values = {"price": v["effectivePrice"], "stock": str(v["stockQuantity"])}
    if v.get("salePrice"):
        values["regularPrice"] = v["price"]
    for name, seen in values.items():
        value_ref = f"{ref}.{name}"
        book.values[value_ref] = ValueEntry(
            value_ref, product_ref, product_id, v["variantId"], VALUE_FIELDS[name], seen
        )
    out["price"] = v["effectivePrice"]
    if v.get("salePrice"):
        out["regularPrice"] = v["price"]
    # Stated for every SKU (the same rule as .NET's on_sale: a sale price below the regular price), so the
    # model never concludes that the store has no sale data.
    out["onSale"] = _on_sale(v)
    out["stock"] = v["stockQuantity"]
    if v.get("availability") and v["availability"] != "available":
        out["availability"] = v["availability"]
    return out


def _on_sale(v: dict[str, Any]) -> bool:
    return bool(v.get("salePrice")) and Decimal(v["salePrice"]) < Decimal(v["price"])


def _register_text_numbers(book: FactBook, name: str, attributes: dict[str, Any], description: str) -> None:
    """Numbers the model may repeat as plain text: product data it was shown (never prices or stock)."""
    book.data_numbers |= numbers_in(name) | numbers_in(description)
    for value in attributes.values():
        for item in value if isinstance(value, list) else [value]:
            if isinstance(item, (int, float, str)) and not isinstance(item, bool):
                book.data_numbers |= numbers_in(str(item))


def _attributes(facts: list[dict[str, Any]]) -> dict[str, Any]:
    """Product-level catalog attributes (SKU facts such as price/color are in the variants)."""
    out: dict[str, Any] = {}
    for f in facts:
        if f.get("variantId") is not None:
            continue
        value = _value(f["value"])
        out[f["field"]] = f"{value} {f['unit']}" if f.get("unit") and value is not None else value
    return out


def _variants(
    rows: list[dict[str, Any]], product_ref: str, product_id: str, refs: RefBook, book: FactBook
) -> tuple[list[dict[str, Any]], dict[str, str]]:
    views, bound = [], {}
    for i, v in enumerate(rows, start=1):
        ref = refs.issue_variant(product_ref, i, product_id, v["variantId"])
        bound[ref] = v["variantId"]
        views.append(_variant(v, ref, product_ref, product_id, book))
    return views, bound


def project_search(
    result: dict[str, Any], refs: RefBook, book: FactBook
) -> tuple[dict[str, Any], list[ProductCard]]:
    intent = result["normalizedIntent"]
    requirements = {r["requirementId"]: r for b in intent["branches"] for r in b["requirements"]}
    understood: list[dict[str, Any]] = []
    for branch in intent["branches"]:
        for r in branch["requirements"]:
            item = _requirement(r)
            if len(intent["branches"]) > 1:
                item["alternative"] = branch["branchId"]
            understood.append(item)
    understood += [_requirement(p) | {"importance": "preference"} for p in intent["preferences"]]
    arguments = result.get("effectiveArguments")

    products: list[dict[str, Any]] = []
    cards: list[ProductCard] = []
    for c in result["candidates"]:
        # Representative SKU first: c1.v1 is the SKU the search chose for this product.
        rows = sorted(c["matchingVariants"], key=lambda v: v["variantId"] != c["representativeVariantId"])
        rows = rows[:_MAX_VARIANTS_SEARCH]
        rep = rows[0] if rows and rows[0]["variantId"] == c["representativeVariantId"] else None
        ref = refs.issue(c["productId"], c["representativeVariantId"])
        variant_views, bound = _variants(rows, ref, c["productId"], refs, book)
        not_verified = sorted(
            {
                requirements[m["requirementId"]]["source"]["quote"]
                for m in c["requirementMatches"]
                if m["status"] != "verified" and m["requirementId"] in requirements
            }
        )
        attributes = _attributes(c["facts"])
        description = (c.get("descriptionHe") or "")[:_MAX_DESCRIPTION]
        _register_text_numbers(book, c["nameHe"], attributes, description)
        item: dict[str, Any] = {
            "ref": ref,
            "name": c["nameHe"],
            "category": c["primaryCategoryCode"],
            "matchClass": c["matchClass"],
            "matchingVariantCount": c["matchingVariantCount"],
            "variants": variant_views,
        }
        if not_verified:
            item["notVerified"] = not_verified
        if attributes:
            item["attributes"] = attributes
        if description:
            item["description"] = description
        products.append(item)
        book.products[ref] = ProductEntry(
            ref=ref,
            product_id=c["productId"],
            name=c["nameHe"],
            match_class=c["matchClass"],
            source="search",
            variants=bound,
            attributes=frozenset(attributes),
            has_description=bool(description),
            search_arguments=arguments,
        )
        cards.append(
            ProductCard(
                product_id=c["productId"],
                product_slug=c["productSlug"],
                name_he=c["nameHe"],
                category=c["primaryCategoryCode"],
                effective_price=rep["effectivePrice"] if rep else None,
                regular_price=rep["price"] if rep and rep.get("salePrice") else None,
                match_class=c["matchClass"],
                variant_id=c["representativeVariantId"],
                sku=rep["sku"] if rep else None,
                color_name=(rep.get("colorNameHe") or rep.get("colorCode")) if rep else None,
                size_label=rep["size"]["label"] if rep and rep.get("size") else None,
                ref=ref,
            )
        )

    coverage = result["coverage"]
    book.counts["count.eligible"] = coverage["structuredEligibleProducts"]
    semantic = "not_requested"
    if coverage["semanticRequested"]:
        semantic = "used" if coverage["semanticAvailable"] else "unavailable"
    view: dict[str, Any] = {
        "status": result["status"],
        "retrievalMode": result["retrievalMode"],
        "understood": understood,
        "coverage": {
            "eligibleProducts": coverage["structuredEligibleProducts"],
            "eligibleProductsRef": "count.eligible",
            "shown": coverage["retrievedEligibleProducts"],
            "allEligibleShown": coverage["allEligibleCandidatesRetrieved"],
            "hasMore": coverage["hasMoreEligibleCandidates"],
            "textRequirementsChecked": coverage["textAssessmentComplete"],
            "semanticRanking": semantic,
        },
        "warnings": result["warnings"],
        "products": products,
    }
    if intent.get("semanticQuery"):
        view["semanticQuery"] = intent["semanticQuery"]
    return view, cards


def project_products(
    result: dict[str, Any],
    refs: RefBook,
    book: FactBook,
    *,
    constrained: bool = False,
    shown_variants: list[str | None] | None = None,
) -> tuple[dict[str, Any], list[ProductCard]]:
    """constrained: the call asked a color/size, so a "requested" list is only the SKUs in that color/size.
    shown_variants: per item, the SKU the reference carried (the one shown to the customer)."""
    items: list[dict[str, Any]] = []
    cards: list[ProductCard] = []
    for index, p in enumerate(result["items"]):
        item: dict[str, Any] = {"availability": p["availability"]}
        if p.get("nameHe"):  # a hidden/unavailable product exposes nothing
            rows = p["variants"][:_MAX_VARIANTS_GET]
            first = rows[0]["variantId"] if rows else None
            ref = refs.issue(p["productId"], first)
            variant_views, bound = _variants(rows, ref, p["productId"], refs, book)
            attributes = _attributes(p["facts"])
            description = (p.get("descriptionHe") or "")[:_MAX_DESCRIPTION]
            _register_text_numbers(book, p["nameHe"], attributes, description)
            scope = p.get("variantScope")
            complete = not p.get("variantsTruncated") and len(variant_views) == p["variantCount"]
            # With an asked color/size the "requested" list is only the SKUs in it: complete for that
            # color/size, never a statement about the product's other colors or sizes.
            subset = constrained and scope not in ("other_options", "shown_and_others")
            item = {
                "ref": ref,
                "name": p["nameHe"],
                "category": p.get("primaryCategoryCode"),
                **item,
                "variantCount": p["variantCount"],
                # Whether variants are ALL the product's active SKUs (every size and color), so "not in
                # black" or "in M only in green" can be read against the whole product.
                "allVariantsListed": complete and not subset,
                "variants": variant_views,
            }
            if subset:
                item["allInAskedColorSizeListed"] = complete
            shown_id = shown_variants[index] if shown_variants and index < len(shown_variants) else None
            if scope == "shown_and_others":
                # availability is the shown SKU's; the variants are the whole product (that SKU first).
                item["variantScope"] = "shown_and_others"
                item["shownVariant"] = next(
                    (view["ref"] for view, v in zip(variant_views, rows) if v["variantId"] == shown_id),
                    "not_active",
                )
            if item["allVariantsListed"] and rows and not any(v.get("size") for v in rows):
                # Every SKU is listed and none has a size: the product is not sold by size (G8 F13), which is
                # not the same as missing in the asked size.
                item["sizes"] = "none"
            if p.get("variantScope") == "other_options":
                # Nothing matches the asked color/size: these SKUs are what the product does come in instead.
                item["variantScope"] = "other_options"
            if description:
                item["description"] = description
            if attributes:
                item["attributes"] = attributes
            book.products[ref] = ProductEntry(
                ref=ref,
                product_id=p["productId"],
                name=p["nameHe"],
                match_class=None,
                source="get_products",
                variants=bound,
                attributes=frozenset(attributes),
                has_description=bool(description),
                search_arguments=None,
            )
            cards.append(
                ProductCard(
                    product_id=p["productId"],
                    product_slug=p.get("productSlug"),
                    name_he=p["nameHe"],
                    category=p.get("primaryCategoryCode"),
                    effective_price=rows[0]["effectivePrice"] if rows else None,
                    variant_id=first,
                    sku=rows[0]["sku"] if rows else None,
                    color_name=(rows[0].get("colorNameHe") or rows[0].get("colorCode")) if rows else None,
                    size_label=rows[0]["size"]["label"] if rows and rows[0].get("size") else None,
                    ref=ref,
                )
            )
        items.append(item)
    return {"status": result["status"], "items": items, "warnings": result["warnings"]}, cards


def tool_error(
    code: str, message: str, *, path: str | None = None, recoverable: bool = True
) -> dict[str, Any]:
    error: dict[str, Any] = {"code": code, "message": message, "recoverable": recoverable}
    if path:
        error["path"] = path
    return {"status": "validation_error" if recoverable else "error", "error": error}
