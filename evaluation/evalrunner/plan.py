"""Builds the executor input (requests.json) for the selected deterministic cases. No truth data is sent or used here."""
from __future__ import annotations

import json
from pathlib import Path

from . import contract
from .package import Case, Package


def executable_kind(case: Case) -> str | None:
    """What the deterministic G1/G2 adapter can execute for this case (None = not executable without other components)."""
    if case.stage == "G2" and case.query is not None and case.method == "Set-based":
        return "set"
    if case.stage in {"G1", "G2"} and case.input is not None and "field" in case.input:
        return "reject"
    return None


def partitions(pkg: Package) -> tuple[list[list[str]], dict[str, list[list[str]]]]:
    """Catalog-derived partitions (every product of the catalog file, sorted; never the expected sets)."""
    slugs = sorted(pkg.products)
    size = contract.MAX_VALUES
    product_chunks = [slugs[i:i + size] for i in range(0, len(slugs), size)]
    k = contract.MAX_VARIANTS_SHOWN
    sku_chunks = {}
    for slug, p in pkg.products.items():
        skus = sorted(v["sku"] for v in p["variants"])
        if len(skus) > k:
            sku_chunks[slug] = [skus[i:i + k] for i in range(0, len(skus), k)]
    return product_chunks, sku_chunks


def build(pkg: Package, cases: list[Case], io_dir: Path, depth: str, extra: list[dict] | None = None) -> list[dict]:
    calls = []
    for case in cases:
        kind = executable_kind(case)
        if kind == "set":
            calls.append({"id": case.id, "kind": kind, "path": contract.SEARCH_PATH,
                          "body": contract.search_request(case.id, case.query), "complete": depth == "full"})
        elif kind == "reject":
            calls.append({"id": case.id, "kind": kind, "path": contract.SEARCH_PATH,
                          "body": contract.input_request(case.id, case.input), "complete": False})
    calls += extra or []
    product_chunks, sku_chunks = partitions(pkg)
    io_dir.mkdir(parents=True, exist_ok=True)
    (io_dir / "requests.json").write_text(json.dumps(
        {"calls": calls, "productPartitions": product_chunks, "skuPartitions": sku_chunks}, ensure_ascii=False, indent=1),
        encoding="utf-8")
    return calls
