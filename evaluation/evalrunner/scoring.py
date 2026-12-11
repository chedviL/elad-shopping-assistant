"""Scoring of executed G1/G2 cases against the package truth (expected-results.json + catalog.json).

Every case ends in exactly one status: PASS, FAIL, ERROR (harness could not obtain evidence; classified INFRASTRUCTURE_ERROR), SKIPPED (deliberately not
run, with the reason) or NOT_IMPLEMENTED (the component does not exist in the tested commit). A case that did not run is
never PASS. A FAIL carries a classification: an automatic, rule-based one, or a manual triage decision from
evaluation/triage.json (which always wins and is shown as such).
"""
from __future__ import annotations

import json
from decimal import Decimal
from pathlib import Path

from . import contract
from .package import EVAL_ROOT, Case, Package
from .plan import executable_kind

PASS, FAIL, ERROR, SKIPPED, NOT_IMPLEMENTED = "PASS", "FAIL", "ERROR", "SKIPPED", "NOT_IMPLEMENTED"
# Classification vocabulary (G5 baseline): every FAIL/ERROR carries one; PASS results carry "PASS".
CLASSIFICATIONS = ("PRODUCT_BUG", "TEST_DEFECT", "SPEC_CONFLICT", "DATA_VERSION_MISMATCH", "NOT_IMPLEMENTED",
                   "INFRASTRUCTURE_ERROR", "UNTRIAGED")

# Why a case is not executed by the deterministic structured runner (stage -> status, reason). Tested commit: cff685e (G5).
# Other layers (conversation refine chains, grounding fixtures, finalize/mutations, orchestrator fault injection) are
# scored by their own runners under evaluation/baseline-g5; these reasons apply only to this runner's view.
NOT_RUN = {
    "G0": (SKIPPED, "intent/tool choice needs a real LLM call; paid runs need explicit approval (live-run plan)"),
    "G3": (SKIPPED, "semantic ranking needs a query embedding (Gemini call); eligible pools are checked by the semantic-pool runner"),
    "G4": (SKIPPED, "chat-level resilience/security: covered by the orchestrator fault-injection runner or the live-run plan"),
    "G5": (SKIPPED, "conversation/grounding: covered by the refine-chain and grounding runners or the live-run plan"),
    "G6": (NOT_IMPLEMENTED, "public API, Angular UI, deployment and load harness are not in the tested commit"),
}


def money(x) -> str:
    return format(Decimal(str(x)), ".2f")


def load_triage() -> dict:
    path = EVAL_ROOT / "triage.json"
    return json.loads(path.read_text(encoding="utf-8")).get("cases", {}) if path.exists() else {}


def _check(checks: list, name: str, ok: bool, detail: str = "") -> bool:
    checks.append({"name": name, "ok": ok, "detail": detail})
    return ok


class Scorer:
    def __init__(self, pkg: Package):
        self.pkg = pkg
        self.types = pkg.registry["types"]

    # ------------------------------------------------------------------------------------------ commercial facts

    def fact_errors(self, product_slug: str, variants: list[dict]) -> list[str]:
        errors = []
        for v in variants:
            sku = v.get("sku")
            if sku not in self.pkg.sku_index:
                errors.append(f"{sku}: unknown SKU"); continue
            p, cv = self.pkg.sku_index[sku]
            if p["slug"] != product_slug:
                errors.append(f"{sku}: belongs to {p['slug']}, shown under {product_slug}")
            eff = cv["salePrice"] if cv["salePrice"] is not None else cv["price"]
            for field, want in (("price", money(cv["price"])), ("effectivePrice", money(eff)),
                                ("salePrice", money(cv["salePrice"]) if cv["salePrice"] is not None else None),
                                ("stockQuantity", cv["stockQuantity"])):
                if field in v and v[field] != want:
                    errors.append(f"{sku}: {field} {v[field]!r} != catalog {want!r}")
            if "availability" in v and v["availability"] != "available":
                errors.append(f"{sku}: availability {v['availability']!r} for an eligible SKU")
        return errors

    # ------------------------------------------------------------------------------------------ set-based

    def score_set(self, case: Case, record: dict | None) -> dict:
        exp = self.pkg.expected[case.id]
        e_products, e_skus = set(exp["products"]), set(exp["skus"])
        checks: list[dict] = []
        res = {"expected": {"productCount": exp["productCount"], "skuCount": exp["skuCount"]}, "checks": checks,
               "hardConstraintViolations": [], "commercialFactErrors": []}
        if record is None or record.get("status") == 0:
            res.update(status=ERROR, detail=(record or {}).get("error", "no response recorded"))
            return res
        http, body = record["status"], record.get("body")
        res["latencyMs"] = round(record.get("elapsedMs", 0.0), 1)
        res["actual"] = {"http": http}
        if http != 200:
            code = body.get("code") if isinstance(body, dict) else None
            res["actual"].update(errorCode=code, errorPath=(body or {}).get("path") if isinstance(body, dict) else None,
                                 errorDetail=((body or {}).get("detail") or (body or {}).get("title")) if isinstance(body, dict) else str(body)[:300])
            _check(checks, "expected HTTP 200", False, f"got HTTP {http} {code}")
            res["status"] = FAIL
            res["autoClassification"] = self.classify_rejection(case, http, code)
            return res

        cov = body["coverage"]
        cands = body["candidates"]
        res["actual"].update(status=body["status"], productCount=cov["structuredEligibleProducts"],
                             skuCount=cov["structuredEligibleVariants"], undecidedProducts=cov["structuredUndecidedProducts"],
                             returnedProducts=len(cands), warnings=body.get("warnings", []))
        _check(checks, "expected HTTP 200", True)
        want_status = {"no_matches", "insufficient_evidence"} if not e_skus else {"success"}
        _check(checks, "result status", body["status"] in want_status, f"{body['status']} (expected {sorted(want_status)})")
        _check(checks, "product count (pre-limit)", cov["structuredEligibleProducts"] == exp["productCount"],
               f"{cov['structuredEligibleProducts']} vs {exp['productCount']}")
        _check(checks, "SKU count (pre-limit)", cov["structuredEligibleVariants"] == exp["skuCount"],
               f"{cov['structuredEligibleVariants']} vs {exp['skuCount']}")
        _check(checks, "coverage self-consistency",
               cov["retrievedEligibleProducts"] == len(cands)
               and cov["hasMoreEligibleCandidates"] == (cov["structuredEligibleProducts"] > len(cands))
               and cov["allEligibleCandidatesRetrieved"] == (cov["structuredEligibleProducts"] == len(cands)),
               json.dumps({k: cov[k] for k in ("retrievedEligibleProducts", "hasMoreEligibleCandidates", "allEligibleCandidatesRetrieved")}))

        # Visible candidates: every product / SKU returned must be in the truth set (same-SKU rule), facts must be right.
        variant_by_id = {}
        for c in cands:
            if c["productSlug"] not in e_products:
                res["hardConstraintViolations"].append(f"product {c['productSlug']} returned but not eligible")
            for v in c["matchingVariants"]:
                variant_by_id[v["variantId"]] = (c["productSlug"], v)
                if v["sku"] not in e_skus:
                    res["hardConstraintViolations"].append(f"SKU {v['sku']} ({c['productSlug']}) returned but does not satisfy a whole branch")
                if not v.get("matchedBranchIds"):
                    res["hardConstraintViolations"].append(f"SKU {v['sku']} has no matchedBranchIds")
            res["commercialFactErrors"] += self.fact_errors(c["productSlug"], c["matchingVariants"])
            if c["representativeVariantId"] not in {v["variantId"] for v in c["matchingVariants"]}:
                res["hardConstraintViolations"].append(f"{c['productSlug']}: representative is not one of its eligible SKUs")
            if c["matchingVariantCount"] < len(c["matchingVariants"]) or c["matchingVariantsTruncated"] != (c["matchingVariantCount"] > len(c["matchingVariants"])):
                res["hardConstraintViolations"].append(f"{c['productSlug']}: inconsistent matchingVariantCount/truncation")
        _check(checks, "returned products/SKUs all eligible (no cross-SKU match)", not res["hardConstraintViolations"],
               "; ".join(res["hardConstraintViolations"][:5]))
        _check(checks, "commercial facts of returned SKUs (price, sale, stock, availability)", not res["commercialFactErrors"],
               "; ".join(res["commercialFactErrors"][:5]))

        if "sort" in case.query:
            self.check_sort(case, exp, cands, variant_by_id, checks)

        complete = self.complete_sets(record, cands, cov, checks)
        partition_fact_errors = [e for p in record.get("partitions") or [] if p.get("status") == 200
                                 for c in p["body"]["candidates"] for e in self.fact_errors(c["productSlug"], c["matchingVariants"])]
        if record.get("partitions"):
            res["commercialFactErrors"] += partition_fact_errors
            _check(checks, "commercial facts of every SKU retrieved through partitions", not partition_fact_errors,
                   "; ".join(partition_fact_errors[:5]))
        if complete is None:
            res["verification"] = "counts+visible-subset"
        else:
            a_products, a_skus = complete
            res["verification"] = "full-set"
            res["actual"]["completeProducts"] = len(a_products)
            res["actual"]["completeSkus"] = len(a_skus)
            missing_p, extra_p = sorted(e_products - a_products), sorted(a_products - e_products)
            missing_s, extra_s = sorted(e_skus - a_skus), sorted(a_skus - e_skus)
            _check(checks, "exact product set", not missing_p and not extra_p, f"missing {missing_p[:8]} extra {extra_p[:8]}")
            _check(checks, "exact SKU set", not missing_s and not extra_s, f"missing {missing_s[:8]} extra {extra_s[:8]}")
            res["setMetrics"] = {"products": {"tp": len(a_products & e_products), "returned": len(a_products), "expected": len(e_products)},
                                 "skus": {"tp": len(a_skus & e_skus), "returned": len(a_skus), "expected": len(e_skus)}}
            if extra_s:
                res["hardConstraintViolations"] += [f"SKU {s} in complete set but not eligible" for s in extra_s]
        res["status"] = PASS if all(c["ok"] for c in checks) else FAIL
        if res["status"] == FAIL:
            res["autoClassification"] = "UNTRIAGED"
        return res

    def complete_sets(self, record: dict, cands: list[dict], cov: dict, checks: list) -> tuple[set, set] | None:
        """Full product/SKU sets from the base response or the partition responses; None if not requested/available."""
        parts = record.get("partitions")
        base_complete = not cov["hasMoreEligibleCandidates"] and not any(c["matchingVariantsTruncated"] for c in cands)
        if base_complete:
            return {c["productSlug"] for c in cands}, {v["sku"] for c in cands for v in c["matchingVariants"]}
        if parts is None:
            return None
        bad = [p["id"] for p in parts if p["status"] != 200]
        if not _check(checks, "partition requests succeeded", not bad, f"failed: {bad[:5]}"):
            return None
        product_parts = [p for p in parts if p["partition"]["kind"] == "products"]
        sku_parts = [p for p in parts if p["partition"]["kind"] == "skus"]
        product_cands = [c for p in product_parts for c in p["body"]["candidates"]] if product_parts else cands
        if product_parts:
            total = sum(p["body"]["coverage"]["structuredEligibleProducts"] for p in product_parts)
            _check(checks, "partitions add up to the pre-limit product count", total == cov["structuredEligibleProducts"],
                   f"{total} vs {cov['structuredEligibleProducts']}")
            _check(checks, "no partition truncated by the product limit",
                   not any(p["body"]["coverage"]["hasMoreEligibleCandidates"] for p in product_parts))
        products, skus = set(), set()
        sku_part_variants: dict[str, set] = {}
        for p in sku_parts:
            for pc in p["body"]["candidates"]:
                if pc["matchingVariantsTruncated"]:
                    _check(checks, f"SKU partition of {pc['productSlug']} not truncated", False, p["id"])
                sku_part_variants.setdefault(pc["productSlug"], set()).update(v["sku"] for v in pc["matchingVariants"])
        for c in product_cands:
            products.add(c["productSlug"])
            if not c["matchingVariantsTruncated"]:
                skus |= {v["sku"] for v in c["matchingVariants"]}
                continue
            got = sku_part_variants.get(c["productSlug"], set())
            if len(got) != c["matchingVariantCount"]:
                _check(checks, f"SKU partitions of {c['productSlug']} add up", False, f"{len(got)} vs {c['matchingVariantCount']}")
            skus |= got
        return products, skus

    def check_sort(self, case: Case, exp: dict, cands: list[dict], variant_by_id: dict, checks: list) -> None:
        groups = exp["priceGroups"]
        best = {prod: Decimal(g["price"]) for g in groups for prod in g["eligibleRepresentatives"]}
        reps = {prod: set(skus) for g in groups for prod, skus in g["eligibleRepresentatives"].items()}
        ordered_best = [Decimal(g["price"]) for g in groups for _ in g["eligibleRepresentatives"]]
        problems = []
        for i, c in enumerate(cands):
            slug, v = variant_by_id.get(c["representativeVariantId"], (None, None))
            if v is None:
                problems.append(f"#{i + 1} {c['productSlug']}: representative not shown"); continue
            price = Decimal(v["effectivePrice"])
            if i < len(ordered_best) and price != ordered_best[i]:
                problems.append(f"#{i + 1} {c['productSlug']}: price {price} where the order requires {ordered_best[i]}")
            if c["productSlug"] in best and (price != best[c["productSlug"]] or v["sku"] not in reps[c["productSlug"]]):
                problems.append(f"#{i + 1} {c['productSlug']}: representative {v['sku']} @ {price} is not its best eligible SKU")
        k = case.query.get("limit")
        _check(checks, f"sort {case.query['sort']} order and representatives" + (f" (top-{k} prefix)" if k else ""),
               not problems, "; ".join(problems[:5]))

    # ------------------------------------------------------------------------------------------ rejection

    def classify_rejection(self, case: Case, http: int, code: str | None) -> str:
        if http >= 500:
            return "PRODUCT_BUG"
        reasons = [contract.classify_operator(contract.wire_clause(*c)["field"], contract.wire_clause(*c)["operator"], self.types)
                   for b in case.query["branches"] for c in b]
        reasons = [r for r in reasons if r]
        # The spec itself refuses a clause of this case: the package expects a set for a request the contract excludes.
        return "SPEC_CONFLICT" if reasons else "PRODUCT_BUG"

    def score_reject(self, case: Case, record: dict | None) -> dict:
        checks: list[dict] = []
        res = {"checks": checks, "expected": {"outcome": "rejected before retrieval (HTTP 400/422)"}}
        if record is None or record.get("status") == 0:
            res.update(status=ERROR, detail=(record or {}).get("error", "no response recorded")); return res
        http, body = record["status"], record.get("body")
        res["latencyMs"] = round(record.get("elapsedMs", 0.0), 1)
        code = body.get("code") if isinstance(body, dict) else None
        res["actual"] = {"http": http, "errorCode": code, "errorPath": body.get("path") if isinstance(body, dict) else None,
                         "errorDetail": body.get("title") if isinstance(body, dict) else None}
        if http == 200:
            res["actual"]["normalizedRequirements"] = [r["key"] + " " + r["operator"] for b in body["normalizedIntent"]["branches"] for r in b["requirements"]]
        ok = _check(checks, "rejected with a client error (no retrieval, no clause dropped)", http in (400, 422), f"HTTP {http} {code}")
        res["status"] = PASS if ok else FAIL
        if not ok:
            res["autoClassification"] = "PRODUCT_BUG"
        return res

    # ------------------------------------------------------------------------------------------ all cases

    def score(self, cases: list[Case], records: dict[str, dict], executed: bool, execution_failed: bool = False) -> list[dict]:
        triage = load_triage()
        out = []
        for case in cases:
            base = {"id": case.id, "title": case.title, "layer": case.layer, "stage": case.stage, "priority": case.priority,
                    "severity": case.severity, "method": case.method}
            kind = executable_kind(case)
            if kind is None:
                status, reason = NOT_RUN.get(case.stage, (SKIPPED, "no deterministic adapter for this case"))
                out.append(base | {"status": status, "reason": reason}); continue
            if not executed:
                if execution_failed:
                    out.append(base | {"status": ERROR, "classification": "INFRASTRUCTURE_ERROR",
                                       "reason": "system execution did not produce responses (see execution.exitCode)"})
                else:
                    out.append(base | {"status": SKIPPED, "reason": "system execution not requested (--no-system)"})
                continue
            res = self.score_set(case, records.get(case.id)) if kind == "set" else self.score_reject(case, records.get(case.id))
            res = base | {"kind": kind} | res
            if res["status"] == ERROR:
                res["classification"] = "INFRASTRUCTURE_ERROR"
            if res["status"] == FAIL:
                t = triage.get(case.id)
                res["classification"] = t["classification"] if t else res.get("autoClassification", "UNTRIAGED")
                res["classificationSource"] = "triage.json" if t else "automatic rule"
                if t:
                    res["triage"] = t
            out.append(res)
        return out


def _slim(record: dict) -> dict:
    """Drops response parts the scorer does not read (facts, requirement statuses) to keep memory low on large runs."""
    body = record.get("body")
    if isinstance(body, dict) and isinstance(body.get("candidates"), list):
        for c in body["candidates"]:
            c.pop("facts", None)
            c.pop("requirementMatches", None)
    return record


def load_records(io_dir: Path) -> dict[str, dict]:
    """Reads responses.jsonl line by line. A truncated last line (executor killed mid-write) is dropped: that case then
    has no record and is reported as ERROR, never as PASS."""
    path = io_dir / "responses.jsonl"
    if not path.exists():
        return {}
    records = {}
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            if not line.strip():
                continue
            try:
                r = json.loads(line)
            except json.JSONDecodeError:
                print(f"warning: unreadable (truncated?) line in {path.name}; its case will be ERROR")
                continue
            records[r["id"]] = _slim(r)
    return records
