"""Package integrity, data-version identity and an independent cross-check of the package oracle.

None of this touches the system under test. The cross-check is a second, deliberately separate implementation of the
documented eligibility rules that reads the ORIGINAL R2.2 release file and the REAL Registry (category isActive flags,
colour families) instead of the package's own catalog copy and partial registry extract.
"""
from __future__ import annotations

import ast
import hashlib
import json
import subprocess
import sys
from collections import Counter
from decimal import Decimal
from pathlib import Path

from .package import CATALOG_RELEASE, Package, catalog_data_dir, read_json

EXPECTED_COUNTS = {"cases": 613, "expected_sets": 401, "empty_sets": 38, "products": 300, "skus": 2068, "eligible_rows": 1716}
ORACLE_ALLOWED_IMPORTS = {"decimal", "pathlib", "json", "hashlib", "sys"}


def _check(name: str, ok: bool | None, detail: str) -> dict:
    return {"name": name, "status": "SKIPPED" if ok is None else ("PASS" if ok else "FAIL"), "detail": detail}


def sha256_file(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def manifest_hashes(pkg: Package) -> dict:
    bad = []
    for name, entry in pkg.manifest["files"].items():
        path = pkg.root / name
        if not path.exists():
            bad.append(f"{name}: missing")
        elif sha256_file(path) != entry["sha256"]:
            bad.append(f"{name}: sha256 differs from package-manifest.json")
    extra = sorted(p.name for p in pkg.root.iterdir() if p.name not in pkg.manifest["files"])
    if extra:
        bad.append(f"unexpected files in package/: {extra}")
    return _check("package files match package-manifest.json", not bad,
                  "; ".join(bad) or f"{len(pkg.manifest['files'])} files, source sha256 {pkg.manifest['source']['sha256']}")


def oracle_independence(pkg: Package) -> dict:
    tree = ast.parse((pkg.root / "reference-oracle.py").read_text(encoding="utf-8"))
    imports = set()
    for node in ast.walk(tree):
        if isinstance(node, ast.Import):
            imports.update(a.name.split(".")[0] for a in node.names)
        elif isinstance(node, ast.ImportFrom):
            imports.add((node.module or "").split(".")[0])
    calls = {n.func.id for n in ast.walk(tree) if isinstance(n, ast.Call) and isinstance(n.func, ast.Name)}
    risky = calls & {"eval", "exec", "open", "__import__", "compile"}
    ok = imports <= ORACLE_ALLOWED_IMPORTS and not risky
    return _check("reference oracle is standalone (stdlib only, no application imports, no eval/exec)", ok,
                  f"imports={sorted(imports)} risky_calls={sorted(risky)}")


def run_package_script(pkg: Package, script: str) -> dict:
    """Runs a reviewed package script in isolated mode (-I) from the package folder; no network, read-only."""
    try:
        proc = subprocess.run([sys.executable, "-I", script], cwd=pkg.root, capture_output=True, text=True,
                              encoding="utf-8", timeout=300)
    except subprocess.TimeoutExpired:
        return _check(f"package {script}", False, "timed out after 300 s")
    out = (proc.stdout.strip() or proc.stderr.strip()).splitlines()
    return _check(f"package {script}", proc.returncode == 0, (out[-1] if out else "") + f" (exit {proc.returncode})")


def counts(pkg: Package) -> dict:
    cases, expected = pkg.cases, pkg.expected
    products = pkg.catalog["products"]
    skus = {v["sku"] for p in products for v in p["variants"]}
    with_query = [c for c in cases if c.query is not None]
    problems = []
    if len(cases) != EXPECTED_COUNTS["cases"]: problems.append(f"cases={len(cases)}")
    if len({c.id for c in cases}) != len(cases): problems.append("duplicate ids")
    if len(expected) != EXPECTED_COUNTS["expected_sets"]: problems.append(f"expected sets={len(expected)}")
    if sum(1 for e in expected.values() if not e["skus"]) != EXPECTED_COUNTS["empty_sets"]: problems.append("empty set count")
    if {c.id for c in with_query} != set(expected): problems.append("query cases and expected ids differ")
    if len(products) != EXPECTED_COUNTS["products"] or len(skus) != EXPECTED_COUNTS["skus"]: problems.append("catalog size")
    for e_id, e in expected.items():
        if not set(e["skus"]) <= skus: problems.append(f"{e_id}: unknown SKU")
        if not set(e["products"]) <= set(pkg.products): problems.append(f"{e_id}: unknown product")
    by_layer = Counter(c.layer for c in cases)
    return _check("case, schema, id and truth-set counts", not problems,
                  "; ".join(problems) or f"{len(cases)} cases {dict(sorted(by_layer.items()))}; {len(expected)} truth sets "
                  f"({EXPECTED_COUNTS['empty_sets']} empty); {len(products)} products / {len(skus)} SKUs exist")


# ------------------------------------------------------------------------------------------------ data version

def data_version(pkg: Package) -> list[dict]:
    root = catalog_data_dir()
    if root is None:
        return [_check("package catalog is the project's R2.2 release", None, "catalog-data/ not found (set ELAD_CATALOG_DATA_DIR)")]
    rel = root / "releases" / "r2.2"
    manifest = read_json(rel / "MANIFEST-r2.2.json")
    products_file = rel / manifest["importFiles"]["products"]
    recorded = next(f["sha256"] for f in manifest["files"] if f["name"] == products_file.name)
    raw = products_file.read_bytes()
    out = [_check("R2.2 products file matches its MANIFEST", hashlib.sha256(raw).hexdigest() == recorded,
                  f"{products_file.name} sha256 {hashlib.sha256(raw).hexdigest()}")]
    crlf = raw.decode("utf-8").replace("\r\n", "\n").replace("\n", "\r\n").encode("utf-8")
    pkg_raw = (pkg.root / "catalog.json").read_bytes()
    out.append(_check(f"package catalog.json == {CATALOG_RELEASE} byte-for-byte (after LF->CRLF)", crlf == pkg_raw,
                      f"package sha256 {hashlib.sha256(pkg_raw).hexdigest()} / R2.2-as-CRLF sha256 {hashlib.sha256(crlf).hexdigest()}"
                      f" / registry.json declares {pkg.registry['sha256']}"))
    out.append(_check(f"package catalog.json == {CATALOG_RELEASE} as parsed JSON", json.loads(raw) == json.loads(pkg_raw),
                      "content equality of the parsed documents"))
    reg = read_json(root / "registry" / "contract-2.1" / "catalog-registry.json")
    parents = {c["slug"]: (c["parentSlug"] or "—") for c in reg["categories"]}
    colors = {c["code"]: c["colorFamily"] for c in reg["colors"]}
    types = {a["key"]: a["dataType"] + (", `" + a["unit"] if a.get("unit") else "") for a in reg["attributeDefinitions"]}
    out.append(_check("package registry.json == real Registry contract 2.1 (tree, colour families, attribute types)",
                      parents == pkg.registry["parents"] and colors == pkg.registry["colors"] and types == pkg.registry["types"],
                      f"{len(parents)} categories, {len(colors)} colours, {len(types)} attribute types; inactive in the real "
                      f"Registry: {[c['slug'] for c in reg['categories'] if not c['isActive']]}"))
    return out


# ------------------------------------------------------------------------------------------------ cross-check

class _CrossOracle:
    """Second implementation of the documented rules (search spec D07/D08, eval plan §3), from the real files."""

    def __init__(self, root: Path):
        reg = read_json(root / "registry" / "contract-2.1" / "catalog-registry.json")
        cat = json.loads((root / "releases" / "r2.2" / "catalog-products-r2.2.json").read_text(encoding="utf-8"),
                         parse_float=Decimal)
        self.parent = {c["slug"]: c["parentSlug"] for c in reg["categories"]}
        self.active = {c["slug"]: c["isActive"] for c in reg["categories"]}
        self.family = {c["code"]: c["colorFamily"] for c in reg["colors"]}
        self._closures: dict[str, set[str]] = {}
        self.children: dict[str, list[str]] = {}
        for slug, parent in self.parent.items():
            if parent:
                self.children.setdefault(parent, []).append(slug)
        self.rows = []
        for p in cat["products"]:
            if not p["isActive"] or not self.visible(p["primaryCategorySlug"]):
                continue
            cats = {p["primaryCategorySlug"]} | {a for a in (p["additionalCategorySlugs"] or []) if self.visible(a)}
            for v in p["variants"]:
                if v["isActive"] and v["stockQuantity"] >= 1:
                    self.rows.append((p, v, cats))

    def visible(self, slug: str) -> bool:
        while slug:
            if not self.active.get(slug, False):
                return False
            slug = self.parent[slug]
        return True

    def closure(self, slug: str) -> set[str]:
        if slug in self._closures:
            return self._closures[slug]
        out, stack = set(), [slug]
        while stack:
            s = stack.pop()
            if self.visible(s):
                out.add(s)
            stack.extend(self.children.get(s, []))
        self._closures[slug] = out
        return out

    def value(self, p, v, cats, key):
        price, sale = Decimal(v["price"]), v["salePrice"]
        match key:
            case "category": return cats
            case "product": return p["slug"]
            case "sku": return v["sku"]
            case "color": return v["colorCode"]
            case "family": return self.family.get(v["colorCode"]) if v["colorCode"] else None
            case "size": return f"{v['sizeSystem']}:{v['sizeLabel']}" if v["sizeSystem"] else None
            case "price": return Decimal(sale) if sale is not None else price
            case "sale": return sale is not None and Decimal(sale) < price
            case "stock": return v["stockQuantity"]
        return p["attributes"].get(key)

    def holds(self, p, v, cats, clause) -> bool:
        key, op, x = clause
        y = self.value(p, v, cats, key)
        if key == "category":
            return bool(self.closure(x) & y) if op == "eq" else False
        if y is None:
            return False  # missing is never a match, for negations too
        if isinstance(y, (int, Decimal)) and not isinstance(y, bool):
            y = Decimal(y)
            x = [Decimal(str(i)) for i in x] if op == "in" else Decimal(str(x))
        if op == "eq": return y == x
        if op == "neq": return y != x
        if op == "in": return y in x
        if op == "lt": return y < x
        if op == "lte": return y <= x
        if op == "gt": return y > x
        if op == "gte": return y >= x
        if op == "contains": return x in y
        if op == "not_contains": return x not in y
        if op == "contains_any": return bool(set(x) & set(y))
        if op == "contains_all": return set(x) <= set(y)
        raise ValueError(op)

    def solve(self, query: dict) -> tuple[set[str], set[str]]:
        products, skus = set(), set()
        for p, v, cats in self.rows:
            if any(all(self.holds(p, v, cats, c) for c in branch) for branch in query["branches"]):
                products.add(p["slug"]); skus.add(v["sku"])
        return products, skus


def crosscheck(pkg: Package) -> dict:
    root = catalog_data_dir()
    if root is None:
        return _check("independent cross-check of the truth sets", None, "catalog-data/ not found")
    oracle = _CrossOracle(root)
    diffs = []
    for case in pkg.cases:
        if case.query is None:
            continue
        products, skus = oracle.solve(case.query)
        e = pkg.expected[case.id]
        if products != set(e["products"]) or skus != set(e["skus"]):
            diffs.append(case.id)
    ok = not diffs and len(oracle.rows) == EXPECTED_COUNTS["eligible_rows"]
    return _check("independent cross-check of all truth sets (real R2.2 file + real Registry, separate code)", ok,
                  f"{len(oracle.rows)} eligible SKU rows; differing sets: {diffs[:20] or 'none'}")


def run_all(pkg: Package) -> list[dict]:
    checks = [manifest_hashes(pkg), counts(pkg), oracle_independence(pkg),
              run_package_script(pkg, "verify.py"), run_package_script(pkg, "reference-oracle.py")]
    checks += data_version(pkg)
    checks.append(crosscheck(pkg))
    return checks
