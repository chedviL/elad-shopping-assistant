"""Loading the extracted evaluation package and selecting cases. Pure data access: no scoring, no system calls."""
from __future__ import annotations

import json
import os
from dataclasses import dataclass, field
from decimal import Decimal
from functools import cached_property
from pathlib import Path

EVAL_ROOT = Path(__file__).resolve().parents[1]
PACKAGE_DIR = EVAL_ROOT / "package"
REPO_ROOT = EVAL_ROOT.parent

# The package version is the SHA-256 of the source file it was extracted from (see package-manifest.json).
PACKAGE_NAME = "elad-dev"
CATALOG_RELEASE = "R2.2"
REGISTRY_CONTRACT = "2.1"


def read_json(path: Path, decimals: bool = False):
    return json.loads(path.read_text(encoding="utf-8"), parse_float=Decimal if decimals else float)


def catalog_data_dir() -> Path | None:
    """Local catalog releases (git-ignored). ELAD_CATALOG_DATA_DIR, else ./catalog-data, else the main checkout next door."""
    candidates = [os.environ.get("ELAD_CATALOG_DATA_DIR"), REPO_ROOT / "catalog-data",
                  REPO_ROOT.parent / "elad-shopping-assistant" / "catalog-data"]
    for c in candidates:
        if c and Path(c, "releases", "r2.2").is_dir():
            return Path(c)
    return None


@dataclass(frozen=True)
class Case:
    raw: dict

    @property
    def id(self) -> str: return self.raw["id"]
    @property
    def layer(self) -> str: return self.raw["layer"]
    @property
    def stage(self) -> str: return self.raw["stage"]
    @property
    def priority(self) -> str: return self.raw["priority"]
    @property
    def severity(self) -> str: return self.raw["severity"]
    @property
    def method(self) -> str: return self.raw["method"]
    @property
    def title(self) -> str: return self.raw["title"]
    @property
    def query(self) -> dict | None: return self.raw.get("query")
    @property
    def input(self) -> dict | None: return self.raw.get("input")


@dataclass
class Package:
    root: Path = PACKAGE_DIR
    _cases: list[Case] = field(default_factory=list, init=False)

    @cached_property
    def manifest(self) -> dict:
        return read_json(self.root.parent / "package-manifest.json")

    @property
    def version(self) -> str:
        return f"{PACKAGE_NAME}@sha256:{self.manifest['source']['sha256'][:16]}"

    @cached_property
    def cases(self) -> list[Case]:
        out: list[Case] = []
        for f in sorted(self.root.glob("*-cases.json")):
            out.extend(Case(c) for c in read_json(f, decimals=True))
        return out

    @cached_property
    def by_id(self) -> dict[str, Case]:
        return {c.id: c for c in self.cases}

    @cached_property
    def expected(self) -> dict[str, dict]:
        return read_json(self.root / "expected-results.json")

    @cached_property
    def registry(self) -> dict:
        return read_json(self.root / "registry.json")

    @cached_property
    def catalog(self) -> dict:
        return read_json(self.root / "catalog.json", decimals=True)

    @cached_property
    def products(self) -> dict[str, dict]:
        return {p["slug"]: p for p in self.catalog["products"]}

    @cached_property
    def sku_index(self) -> dict[str, tuple[dict, dict]]:
        """sku -> (product, variant) from the package catalog (the commercial truth for fact checks)."""
        return {v["sku"]: (p, v) for p in self.catalog["products"] for v in p["variants"]}

    def select(self, ids=None, stages=None, layers=None, priorities=None) -> list[Case]:
        out = self.cases
        if ids:
            missing = [i for i in ids if i not in self.by_id]
            if missing:
                raise SystemExit(f"Unknown case id(s): {', '.join(missing)}")
            out = [self.by_id[i] for i in ids]
        if stages:
            out = [c for c in out if c.stage in stages]
        if layers:
            out = [c for c in out if c.layer in layers]
        if priorities:
            out = [c for c in out if c.priority in priorities]
        return out
