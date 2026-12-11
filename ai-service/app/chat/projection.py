"""What the model receives from a real tool result (search spec §13.4), and request-local references.

The model gets compact facts and refs (c1, c2, ...), never raw database ids as authority. Each ref is bound
in code to the exact product/variant of the result it came from; get_products resolves refs and positions
only through this book or the trusted displayed products, never from an id the model wrote.
"""

from dataclasses import dataclass
from typing import Any

from app.chat.schemas import DisplayedProduct, ProductCard

_MAX_VARIANTS_SEARCH = 4
_MAX_VARIANTS_GET = 10
_MAX_DESCRIPTION = 400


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


def _variant(v: dict[str, Any]) -> dict[str, Any]:
    out: dict[str, Any] = {"color": v.get("colorNameHe") or v.get("colorCode")}
    if v.get("size"):
        out["size"] = v["size"]["label"]
    out["price"] = v["effectivePrice"]
    if v.get("salePrice"):
        out["regularPrice"] = v["price"]
    out["stock"] = v["stockQuantity"]
    if v.get("availability") and v["availability"] != "available":
        out["availability"] = v["availability"]
    return out


def _facts(facts: list[dict[str, Any]], variant_id: str | None) -> dict[str, Any]:
    out: dict[str, Any] = {}
    for f in facts:
        if f.get("variantId") not in (None, variant_id):
            continue
        value = _value(f["value"])
        out[f["field"]] = f"{value} {f['unit']}" if f.get("unit") and value is not None else value
    return out


def project_search(result: dict[str, Any], refs: RefBook) -> tuple[dict[str, Any], list[ProductCard]]:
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

    products: list[dict[str, Any]] = []
    cards: list[ProductCard] = []
    for c in result["candidates"]:
        rep = next((v for v in c["matchingVariants"] if v["variantId"] == c["representativeVariantId"]), None)
        ref = refs.issue(c["productId"], c["representativeVariantId"])
        not_verified = sorted(
            {
                requirements[m["requirementId"]]["source"]["quote"]
                for m in c["requirementMatches"]
                if m["status"] != "verified" and m["requirementId"] in requirements
            }
        )
        item: dict[str, Any] = {
            "ref": ref,
            "name": c["nameHe"],
            "category": c["primaryCategoryCode"],
            "matchClass": c["matchClass"],
        }
        if rep:
            item["price"] = rep["effectivePrice"]
            if rep.get("salePrice"):
                item["regularPrice"] = rep["price"]
        item["matchingVariantCount"] = c["matchingVariantCount"]
        item["matchingVariants"] = [_variant(v) for v in c["matchingVariants"][:_MAX_VARIANTS_SEARCH]]
        if not_verified:
            item["notVerified"] = not_verified
        facts = _facts(c["facts"], c["representativeVariantId"])
        if facts:
            item["facts"] = facts
        products.append(item)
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
            )
        )

    coverage = result["coverage"]
    semantic = "not_requested"
    if coverage["semanticRequested"]:
        semantic = "used" if coverage["semanticAvailable"] else "unavailable"
    view: dict[str, Any] = {
        "status": result["status"],
        "retrievalMode": result["retrievalMode"],
        "understood": understood,
        "coverage": {
            "eligibleProducts": coverage["structuredEligibleProducts"],
            "shown": coverage["retrievedEligibleProducts"],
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


def project_products(result: dict[str, Any], refs: RefBook) -> tuple[dict[str, Any], list[ProductCard]]:
    items: list[dict[str, Any]] = []
    cards: list[ProductCard] = []
    for p in result["items"]:
        item: dict[str, Any] = {"availability": p["availability"]}
        if p.get("nameHe"):  # a hidden/unavailable product exposes nothing
            first = p["variants"][0]["variantId"] if p["variants"] else None
            item = {
                "ref": refs.issue(p["productId"], first),
                "name": p["nameHe"],
                "category": p.get("primaryCategoryCode"),
                **item,
                "variantCount": p["variantCount"],
                "variants": [_variant(v) for v in p["variants"][:_MAX_VARIANTS_GET]],
            }
            if p.get("descriptionHe"):
                item["description"] = p["descriptionHe"][:_MAX_DESCRIPTION]
            facts = _facts(p["facts"], None)
            if facts:
                item["facts"] = facts
            cards.append(
                ProductCard(
                    product_id=p["productId"],
                    product_slug=p.get("productSlug"),
                    name_he=p["nameHe"],
                    category=p.get("primaryCategoryCode"),
                    effective_price=p["variants"][0]["effectivePrice"] if p["variants"] else None,
                    variant_id=first,
                    sku=p["variants"][0]["sku"] if p["variants"] else None,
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
