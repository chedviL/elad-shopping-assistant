"""Self-tests of the evaluator: a scorer that cannot fail is worthless. Each test builds a perfect synthetic response from
the package truth, corrupts one thing, and checks that the scorer reports it (and never turns 'not run' into PASS).

Run (from evaluation/):  uv run python -m unittest discover -s tests -v
"""
from __future__ import annotations

import copy
import unittest
from decimal import Decimal

from evalrunner import contract
from evalrunner.package import Package
from evalrunner.scoring import ERROR, FAIL, NOT_IMPLEMENTED, PASS, SKIPPED, Scorer

PKG = Package()


def money(x) -> str:
    return format(Decimal(str(x)), ".2f")


def perfect_record(case_id: str, sort: str | None = None) -> dict:
    """A response exactly as a correct system would return it (all candidates, untruncated) — test fixture only."""
    exp = PKG.expected[case_id]
    by_product: dict[str, list] = {}
    for sku in exp["skus"]:
        p, v = PKG.sku_index[sku]
        eff = v["salePrice"] if v["salePrice"] is not None else v["price"]
        by_product.setdefault(p["slug"], []).append({
            "variantId": sku, "sku": sku, "price": money(v["price"]), "effectivePrice": money(eff),
            "salePrice": money(v["salePrice"]) if v["salePrice"] is not None else None,
            "stockQuantity": v["stockQuantity"], "availability": "available", "matchedBranchIds": ["b1"]})
    cands = []
    for slug, vs in by_product.items():
        vs.sort(key=lambda v: (Decimal(v["effectivePrice"]) * (-1 if sort == "desc" else 1), v["sku"]))
        cands.append({"productSlug": slug, "matchingVariants": vs, "matchingVariantCount": len(vs),
                      "matchingVariantsTruncated": False, "representativeVariantId": vs[0]["variantId"]})
    if sort:
        cands.sort(key=lambda c: Decimal(c["matchingVariants"][0]["effectivePrice"]) * (-1 if sort == "desc" else 1))
    n = len(cands)
    return {"id": case_id, "status": 200, "elapsedMs": 5.0, "body": {
        "status": "success" if n else "no_matches", "warnings": [], "candidates": cands,
        "coverage": {"structuredEligibleProducts": n, "structuredEligibleVariants": len(exp["skus"]),
                     "structuredUndecidedProducts": 0, "retrievedEligibleProducts": n,
                     "hasMoreEligibleCandidates": False, "allEligibleCandidatesRetrieved": True}}}


def score(case_id: str, record: dict | None) -> dict:
    return Scorer(PKG).score([PKG.by_id[case_id]], {case_id: record} if record else {}, executed=True)[0]


def failed(result: dict) -> list[str]:
    return [c["name"] for c in result.get("checks", []) if not c["ok"]]


class SetScoring(unittest.TestCase):
    def test_perfect_response_passes(self):
        r = score("SMOKE-001", perfect_record("SMOKE-001"))
        self.assertEqual(r["status"], PASS, failed(r))
        self.assertEqual(r["verification"], "full-set")

    def test_empty_truth_with_no_matches_passes(self):
        self.assertEqual(score("SMOKE-023", perfect_record("SMOKE-023"))["status"], PASS)

    def test_wrong_price_is_a_commercial_fact_error(self):
        rec = perfect_record("SMOKE-001")
        rec["body"]["candidates"][0]["matchingVariants"][0]["effectivePrice"] = "1.00"
        r = score("SMOKE-001", rec)
        self.assertEqual(r["status"], FAIL)
        self.assertTrue(r["commercialFactErrors"])

    def test_wrong_stock_is_a_commercial_fact_error(self):
        rec = perfect_record("SMOKE-001")
        rec["body"]["candidates"][0]["matchingVariants"][0]["stockQuantity"] += 1
        self.assertEqual(score("SMOKE-001", rec)["status"], FAIL)

    def test_cross_sku_match_is_a_hard_constraint_violation(self):
        rec = perfect_record("SMOKE-001")
        cand = rec["body"]["candidates"][0]
        other = next(v["sku"] for v in PKG.products[cand["productSlug"]]["variants"] if v["sku"] not in PKG.expected["SMOKE-001"]["skus"])
        cand["matchingVariants"].append(dict(cand["matchingVariants"][0], sku=other, variantId=other))
        cand["matchingVariantCount"] += 1
        r = score("SMOKE-001", rec)
        self.assertEqual(r["status"], FAIL)
        self.assertTrue(any(other in v for v in r["hardConstraintViolations"]))

    def test_missing_product_fails_exact_set_and_count(self):
        rec = perfect_record("SMOKE-001")
        rec["body"]["candidates"].pop()
        rec["body"]["coverage"].update(structuredEligibleProducts=3, retrievedEligibleProducts=3, structuredEligibleVariants=3)
        r = score("SMOKE-001", rec)
        self.assertIn("exact product set", failed(r))
        self.assertIn("product count (pre-limit)", failed(r))

    def test_count_mismatch_alone_fails(self):
        rec = perfect_record("SMOKE-001")
        rec["body"]["coverage"]["structuredEligibleVariants"] += 1
        self.assertIn("SKU count (pre-limit)", failed(score("SMOKE-001", rec)))

    def test_wrong_status_for_empty_result_fails(self):
        rec = perfect_record("SMOKE-023")
        rec["body"]["status"] = "success"
        self.assertEqual(score("SMOKE-023", rec)["status"], FAIL)

    def test_sort_order_violation_fails(self):
        rec = perfect_record("SMOKE-025", sort="asc")
        c = rec["body"]["candidates"]
        c[0], c[-1] = c[-1], c[0]
        r = score("SMOKE-025", rec)
        self.assertEqual(r["status"], FAIL)
        self.assertTrue(any(n.startswith("sort asc") for n in failed(r)))

    def test_sorted_perfect_response_passes(self):
        for cid, s in (("SMOKE-025", "asc"), ("SMOKE-026", "desc")):
            r = score(cid, perfect_record(cid, sort=s))
            self.assertEqual(r["status"], PASS, (cid, failed(r)))

    def test_incomplete_response_without_partitions_is_only_counts_verified(self):
        rec = perfect_record("STRUCTURED-001")
        body = rec["body"]
        body["candidates"] = body["candidates"][:24]
        body["coverage"].update(retrievedEligibleProducts=24, hasMoreEligibleCandidates=True, allEligibleCandidatesRetrieved=False)
        r = score("STRUCTURED-001", rec)
        self.assertEqual(r["verification"], "counts+visible-subset")

    def test_partitions_that_do_not_add_up_fail(self):
        rec = perfect_record("STRUCTURED-001")
        body = rec["body"]
        all_cands = body["candidates"]
        body["candidates"] = all_cands[:24]
        body["coverage"].update(retrievedEligibleProducts=24, hasMoreEligibleCandidates=True, allEligibleCandidatesRetrieved=False)
        part_cands = all_cands[:-1]  # one product lost across partitions
        rec["partitions"] = [{"id": "p0", "status": 200, "partition": {"kind": "products", "index": 0}, "body": {
            "candidates": part_cands, "coverage": {"structuredEligibleProducts": len(part_cands), "hasMoreEligibleCandidates": False}}}]
        r = score("STRUCTURED-001", rec)
        self.assertEqual(r["status"], FAIL)
        self.assertIn("partitions add up to the pre-limit product count", failed(r))

    def test_no_response_is_error_not_pass(self):
        self.assertEqual(score("SMOKE-001", None)["status"], ERROR)
        self.assertEqual(score("SMOKE-001", {"id": "SMOKE-001", "status": 0, "error": "timeout"})["status"], ERROR)


class RejectionScoring(unittest.TestCase):
    def test_rejection_passes(self):
        rec = {"id": "SMOKE-027", "status": 422, "elapsedMs": 1, "body": {"code": "invalid_operator", "path": "search.branches[0].must[0].operator"}}
        self.assertEqual(score("SMOKE-027", rec)["status"], PASS)

    def test_acceptance_of_invalid_input_is_a_bug(self):
        rec = {"id": "SMOKE-027", "status": 200, "elapsedMs": 1, "body": {"normalizedIntent": {"branches": [{"requirements": []}]}}}
        r = score("SMOKE-027", rec)
        self.assertEqual((r["status"], r["classification"]), (FAIL, "PRODUCT_BUG"))

    def test_server_error_on_set_case_is_a_bug(self):
        r = score("SMOKE-001", {"id": "SMOKE-001", "status": 500, "elapsedMs": 1, "body": {"code": None}})
        self.assertEqual((r["status"], r["classification"]), (FAIL, "PRODUCT_BUG"))

    def test_rejection_of_spec_excluded_operator_is_spec_conflict(self):
        case = next(c for c in PKG.cases if c.query and any(k in PKG.registry["types"] and o == "in"
                    and PKG.registry["types"][k].startswith(("integer", "decimal")) for b in c.query["branches"] for k, o, _ in b))
        r = Scorer(PKG).score([case], {case.id: {"id": case.id, "status": 422, "elapsedMs": 1, "body": {"code": "invalid_operator"}}}, True)[0]
        self.assertEqual(r["classification"], "SPEC_CONFLICT")


class NotRun(unittest.TestCase):
    def test_non_deterministic_layers_are_never_pass(self):
        results = Scorer(PKG).score(PKG.cases, {}, executed=False)
        self.assertFalse([r for r in results if r["status"] == PASS])
        self.assertEqual({r["status"] for r in results if r["stage"] == "G6"}, {NOT_IMPLEMENTED})
        self.assertEqual({r["status"] for r in results if r["stage"] == "G0"}, {SKIPPED})

    def test_failed_execution_is_infrastructure_error_not_skipped(self):
        case = next(c for c in PKG.cases if c.stage == "G2" and c.query)
        r = Scorer(PKG).score([case], {}, executed=False, execution_failed=True)[0]
        self.assertEqual((r["status"], r["classification"]), ("ERROR", "INFRASTRUCTURE_ERROR"))


class Adapter(unittest.TestCase):
    def test_field_mapping(self):
        self.assertEqual(contract.wire_clause("price", "lte", "300.00")["field"], "effective_price")
        self.assertEqual(contract.wire_clause("family", "eq", "blue")["field"], "color_family")
        self.assertEqual(contract.wire_clause("stock", "gte", 3)["field"], "quantity")
        self.assertEqual(contract.wire_clause("stock", "gte", 3)["operator"], "eq")
        self.assertEqual(contract.wire_clause("waterproof", "eq", True)["values"], ["true"])
        self.assertEqual(contract.wire_clause("material", "in", ["wool", "linen"])["field"], "attribute.material")

    def test_operators_are_never_rewritten(self):
        for case in PKG.cases:
            for branch in (case.query or {}).get("branches", []):
                for key, op, _ in branch:
                    if not (key == "stock" and op == "gte"):
                        self.assertEqual(contract.wire_clause(key, op, "x")["operator"], op)

    def test_requests_carry_no_truth(self):
        body = contract.search_request("SMOKE-001", copy.deepcopy(PKG.by_id["SMOKE-001"].query))
        text = str(body)
        self.assertNotIn("F-SNK-0001", text)
        self.assertNotIn("expected", text)


if __name__ == "__main__":
    unittest.main()
