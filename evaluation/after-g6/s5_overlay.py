"""Expectation overlay for product decision S5 (general color = color family; a named shade stays exact).

    uv run python after-g6/s5_overlay.py            # from evaluation/: writes after-g6/s5-overlay.json

The original package expectations (package/expected-results.json) are NOT changed. For the package cases whose query
uses a general color (a color code that is also a family code and whose family has other shades), this computes the
set the decision implies, independently: from the package R2.2 catalog + registry with the evaluator's own oracle
(live/oracle.py), not from the product's updated SearchOracle. Scoring an After run reports these cases twice: against
the original expectation and against the overlay, so a decision-driven change is never counted as a regression or a fix.
"""

from __future__ import annotations

import json
import sys
from decimal import Decimal
from pathlib import Path

sys.path.insert(0, "live")
sys.path.insert(0, ".")
import oracle as o  # noqa: E402
from evalrunner.package import Package  # noqa: E402

DECISION = ("S5 (owner decision, 2026-12-12; product abc5a66): a general color word = its whole color family; a named "
            "shade stays exact; an explicit exact request keeps the code. Same SKU scope and operators (neq excludes "
            "the family).")


def _eff(v: dict) -> Decimal:
    return Decimal(str(v["salePrice"])) if v.get("salePrice") is not None else Decimal(str(v["price"]))


def evaluate(query: dict, family_codes: set[str]) -> tuple[list[str], list[str]]:
    """Set of (products, SKUs) for the package query triples with general colors read as families (empty set = exact)."""
    products, skus = set(), set()
    for branch in query["branches"]:
        for x in o.C["products"]:
            if not x["isActive"]:
                continue
            cats = [x["primaryCategorySlug"], *(x.get("additionalCategorySlugs") or [])]
            if any(f == "category" and not any(o.under(c, v) for c in cats) for f, _, v in branch):
                continue
            if any(f == "product" and x["slug"] != v for f, _, v in branch):
                continue
            for v in x["variants"]:
                if v["isActive"] and v["stockQuantity"] >= 1 and _matches(v, branch, family_codes):
                    products.add(x["slug"])
                    skus.add(v["sku"])
    return sorted(products), sorted(skus)


def _matches(v: dict, branch: list, family_codes: set[str]) -> bool:
    for field, op, value in branch:
        if field == "color":
            codes = value if isinstance(value, list) else [value]
            fam = o.FAMILY.get(v["colorCode"])
            hit = any((fam == c) if c in family_codes else (v["colorCode"] == c) for c in codes)
            if (op in ("eq", "in") and not hit) or (op == "neq" and hit):
                return False
        elif field == "size":
            if f"{v['sizeSystem']}:{v['sizeLabel']}" != value:
                return False
        elif field == "price":
            if op == "lte" and not _eff(v) <= Decimal(str(value)):
                return False
    return True


def main() -> None:
    pkg = Package()
    fam = pkg.registry["colors"]
    base = {c for c, f in fam.items() if c in set(fam.values())}
    general = {b for b in base if sum(1 for _, f in fam.items() if f == b) > 1}  # families with other shades
    out = {"decision": DECISION, "familyCodes": sorted(general), "cases": {}}
    for case in pkg.cases:
        q = case.raw.get("query")
        if not q or case.layer not in ("smoke", "structured-search"):
            continue
        colors = [t for b in q["branches"] for t in b if t[0] == "color"]
        if not colors or not any(c in general for t in colors for c in (t[2] if isinstance(t[2], list) else [t[2]])):
            continue
        products, skus = evaluate(q, general)
        orig = pkg.expected[case.id]
        out["cases"][case.id] = {"query": q, "original": {"products": orig["products"], "skus": orig["skus"]},
                                 "s5": {"products": products, "skus": skus},
                                 "changed": products != sorted(orig["products"]) or skus != sorted(orig["skus"])}
        # self-check of the evaluator: without the family reading it must reproduce the package expectation exactly
        p0, s0 = evaluate(q, set())
        assert (p0, s0) == (sorted(orig["products"]), sorted(orig["skus"])), f"overlay oracle disagrees with the package on {case.id}"
    Path("after-g6/s5-overlay.json").write_text(json.dumps(out, ensure_ascii=False, indent=1), encoding="utf-8")
    for cid, c in out["cases"].items():
        print(cid, "changed" if c["changed"] else "same", len(c["original"]["products"]), "->", len(c["s5"]["products"]),
              "products;", len(c["original"]["skus"]), "->", len(c["s5"]["skus"]), "skus")


if __name__ == "__main__":
    main()
