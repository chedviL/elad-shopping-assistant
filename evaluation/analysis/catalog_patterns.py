"""Independent catalog-level breadth analysis for answer-layer risks (no product code, no network).

Measures how often the conditions behind known answer-layer risks occur in the R2.2 catalog:
  * name containment between products (cards/paragraph matching by name),
  * products whose active in-stock SKUs differ in effective price (card SKU/price mixing),
  * whole-number effective prices (raw-number check only catches decimals or numbers next to a currency sign),
  * stock values that would appear as bare small integers.
Writes JSON to stdout.
"""
import json
import sys
from decimal import Decimal

sys.path.insert(0, ".")
from evalrunner.package import Package  # noqa: E402


def effective(v):
    return Decimal(v["salePrice"]) if v.get("salePrice") else Decimal(v["price"])


def main():
    p = Package.load() if hasattr(Package, "load") else Package()
    products = [x for x in p.catalog["products"]]
    active = [x for x in products if x["isActive"]]
    names = {x["slug"]: x["nameHe"] for x in active}
    pairs = [(a, b) for a in names for b in names if a != b and names[a] in names[b]]
    involved = {s for pr in pairs for s in pr}

    multi_price = 0
    multi_price_color = 0
    whole_prices = 0
    skus = 0
    sale_skus = 0
    stock_small = 0
    for x in active:
        live = [v for v in x["variants"] if v["isActive"] and v["stockQuantity"] > 0]
        prices = {effective(v) for v in live}
        if len(prices) > 1:
            multi_price += 1
        by_color = {}
        for v in live:
            by_color.setdefault(v["colorCode"], set()).add(effective(v))
        if len({frozenset(s) for s in by_color.values()}) > 1:
            multi_price_color += 1
        for v in x["variants"]:
            if not v["isActive"]:
                continue
            skus += 1
            if effective(v) == effective(v).to_integral_value():
                whole_prices += 1
            if v.get("salePrice"):
                sale_skus += 1
            if 0 < v["stockQuantity"] <= 5:
                stock_small += 1

    out = {
        "activeProducts": len(active),
        "nameContainment": {
            "pairs": len(pairs),
            "productsInvolved": len(involved),
            "examples": [[names[a], names[b]] for a, b in pairs[:8]],
        },
        "productsWithDifferentPricesAcrossLiveSkus": multi_price,
        "productsWhereColorsDifferInPrice": multi_price_color,
        "activeSkus": skus,
        "activeSkusWithWholeNumberEffectivePrice": whole_prices,
        "activeSkusOnSale": sale_skus,
        "activeSkusWithStock1to5": stock_small,
    }
    json.dump(out, sys.stdout, ensure_ascii=False, indent=2)


if __name__ == "__main__":
    main()
