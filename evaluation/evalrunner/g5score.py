"""Scoring of the G5 tool-level layers. Truth comes from the independent cross-oracle over the R2.2 files (sets), from
the catalog file (facts) and from the documented meaning of each data change (finalize); never from the system.

Statuses: PASS / FAIL / ERROR / SKIPPED / NOT_IMPLEMENTED. FAIL and ERROR carry a classification
(PRODUCT_BUG, TEST_DEFECT, SPEC_CONFLICT, DATA_VERSION_MISMATCH, NOT_IMPLEMENTED, INFRASTRUCTURE_ERROR, UNTRIAGED).
Probes are scored as OBSERVATION records: they document a behaviour against the spec; the finding list decides severity.
"""
from __future__ import annotations

from decimal import Decimal

from .g5plan import state_triples
from .integrity import _CrossOracle
from .package import Case, Package, catalog_data_dir
from .scoring import ERROR, FAIL, NOT_IMPLEMENTED, PASS, SKIPPED, Scorer, _check, load_triage


def _wire_set(args: dict) -> tuple[set, set, str | None]:
    must = {(c["field"], c["operator"], tuple(sorted(c["values"]))) for b in args["branches"] for c in b["must"]}
    prefs = {(c["field"], c["operator"], tuple(sorted(c["values"]))) for c in (args.get("preferences") or [])}
    sort = (args.get("options") or {}).get("sortBy")
    return must, prefs, sort


class G5Scorer:
    def __init__(self, pkg: Package):
        self.pkg = pkg
        self.base = Scorer(pkg)
        self.oracle = _CrossOracle(catalog_data_dir())

    # --------------------------------------------------------------------------------------------- conversation

    def expected_wire(self, state: dict) -> tuple[set, set, str | None]:
        from .g5plan import _arguments
        args = _arguments(state, {k: "x" for k in state})
        return _wire_set(args)

    def score_conversation(self, case: Case, records: dict[str, dict]) -> dict:
        turns = []
        status = PASS
        unsupported = False
        for i, turn in enumerate(case.raw["turns"], start=1):
            cid = f"{case.id}#t{i}"
            rec = records.get(cid)
            checks: list[dict] = []
            t = {"turn": i, "message": turn["message"], "tool": turn["tool"], "checks": checks}
            if turn["tool"] == "get_products" and ("{" in turn["message"] or turn["delta"] == "@feature"):
                t["status"] = SKIPPED
                t["reason"] = "package turn uses an unresolved template placeholder ({name1}/{uniqueFeature})"
                turns.append(t)
                continue
            if rec is None or rec.get("status") == 0:
                t["status"] = ERROR
                t["detail"] = (rec or {}).get("error", "no response recorded")
                turns.append(t); status = ERROR; continue
            body = rec.get("body") or {}
            if "priceLT" in turn["delta"]:
                ok = rec["status"] == 422 and body.get("code") == "unsupported_requirement"
                _check(checks, "relative price is refused explicitly (never searched without the comparison)", ok,
                       f"HTTP {rec['status']} {body.get('code')}")
                t["status"] = NOT_IMPLEMENTED if ok else FAIL
                unsupported = unsupported or ok
                if not ok:
                    status = FAIL
                turns.append(t)
                continue
            if turn["tool"] == "get_products":
                t.update(self._score_get(rec, records, case, i, checks))
            else:
                t.update(self._score_search_turn(rec, turn, checks))
            if t["status"] == FAIL:
                status = FAIL if status != ERROR else status
            turns.append(t)
        if status == PASS and unsupported:
            status = NOT_IMPLEMENTED
        skipped = [t["turn"] for t in turns if t["status"] == SKIPPED]
        if status == PASS and skipped:
            # never report a conversation as passed when some of its turns did not run
            status = SKIPPED
        res = {"status": status, "turns": turns}
        if status == SKIPPED:
            res["reason"] = f"turns {skipped} not executable (unresolved package template); the other turns passed"
        if status == FAIL:
            res["autoClassification"] = "UNTRIAGED"
        if status == NOT_IMPLEMENTED:
            res["reason"] = "relative-price refine (cheaper than a displayed product) is refused explicitly: not implemented"
        return res

    def _score_search_turn(self, rec: dict, turn: dict, checks: list) -> dict:
        body = rec.get("body") or {}
        out = {"latencyMs": round(rec.get("elapsedMs", 0.0), 1)}
        if not _check(checks, "HTTP 200", rec["status"] == 200, f"HTTP {rec['status']} {body.get('code')} {body.get('title')}"):
            out["status"] = FAIL
            out["actual"] = {"http": rec["status"], "code": body.get("code"), "path": body.get("path"), "title": body.get("title")}
            return out
        state = turn["state"]
        exp_must, exp_prefs, exp_sort = self.expected_wire(state)
        got_must, got_prefs, got_sort = _wire_set(body["effectiveArguments"])
        _check(checks, "effective hard conditions = expected state (unchanged keys survive, changed keys replaced)",
               got_must == exp_must, f"missing {sorted(exp_must - got_must)} extra {sorted(got_must - exp_must)}")
        _check(checks, "effective preferences = expected state", got_prefs == {(f, o, v) for f, o, v in exp_prefs},
               f"got {sorted(got_prefs)} expected {sorted(exp_prefs)}")
        _check(checks, "effective sort = expected", got_sort == exp_sort, f"{got_sort} vs {exp_sort}")
        hard, _, sort, _ = state_triples(state)
        e_products, e_skus = self.oracle.solve({"branches": [hard]})
        cands = body["candidates"]
        cov = body["coverage"]
        sets = self.base.complete_sets(rec, cands, cov, checks)
        if sets is None:
            _check(checks, "complete set obtained", False, "partitions missing")
        else:
            a_products, a_skus = sets
            _check(checks, "exact product set (independent oracle)", a_products == e_products,
                   f"missing {sorted(e_products - a_products)[:6]} extra {sorted(a_products - e_products)[:6]}")
            _check(checks, "exact SKU set (independent oracle)", a_skus == e_skus,
                   f"missing {len(e_skus - a_skus)} extra {len(a_skus - e_skus)}")
            _check(checks, "count = shown + undisplayed (structuredEligibleProducts)", cov["structuredEligibleProducts"] == len(e_products),
                   f"{cov['structuredEligibleProducts']} vs {len(e_products)}")
        expected_status = "success" if e_products else "no_matches"
        _check(checks, "status success / no_matches", body["status"] == expected_status, f"{body['status']} vs {expected_status}")
        errs = []
        for c in cands:
            errs += self.base.fact_errors(c["productSlug"], c["matchingVariants"])
        _check(checks, "every shown price / stock / sale fact equals the catalog", not errs, "; ".join(errs[:4]))
        if sort:
            prices = []
            for c in cands:
                rep = next((v for v in c["matchingVariants"] if v["variantId"] == c["representativeVariantId"]), None)
                prices.append(Decimal(rep["effectivePrice"]) if rep else None)
            ordered = all(p is not None for p in prices) and (prices == sorted(prices) if sort == "asc" else prices == sorted(prices, reverse=True))
            _check(checks, f"displayed order follows sort={sort}", ordered, str([str(p) for p in prices[:8]]))
        out["counts"] = {"eligibleProducts": cov["structuredEligibleProducts"], "shown": len(cands)}
        out["status"] = PASS if all(c["ok"] for c in checks) else FAIL
        return out

    def _score_get(self, rec: dict, records: dict, case: Case, i: int, checks: list) -> dict:
        body = rec.get("body") or {}
        out = {"latencyMs": round(rec.get("elapsedMs", 0.0), 1)}
        if not _check(checks, "HTTP 200", rec["status"] == 200, f"HTTP {rec['status']} {body.get('code')} {body.get('title')}"):
            out["status"] = FAIL
            return out
        sent = rec["sent"]["resolvedReferences"]
        got = [it["productId"] for it in body["items"]]
        _check(checks, "items are exactly the referenced displayed products, in order", got == [r["productId"] for r in sent],
               f"{got} vs {[r['productId'] for r in sent]}")
        errs = []
        for it in body["items"]:
            if it.get("productSlug"):
                errs += self.base.fact_errors(it["productSlug"], it["variants"])
        _check(checks, "every returned price / stock fact equals the catalog", not errs, "; ".join(errs[:4]))
        out["status"] = PASS if all(c["ok"] for c in checks) else FAIL
        return out

    # ------------------------------------------------------------------------------------------------- finalize

    EXPECT = {
        # field -> (c1 eligible after change?, c1 price status, extra)
        "GROUNDING-021": dict(c1_eligible=False),
        "GROUNDING-022": dict(c1_eligible=True, price=("changed", "289.90")),
        "GROUNDING-023": dict(c1_eligible=False, price=("changed", "359.90")),
        "GROUNDING-024": dict(c1_eligible=False, price=("changed", "301.00")),
        "GROUNDING-025": dict(c1_eligible=True, price=("current", None), regular=("changed", "400.00")),
        "GROUNDING-026": dict(c1_eligible=False, price=("unavailable", None)),
        "GROUNDING-027": dict(c1_eligible=False, price=("unavailable", None)),
        "GROUNDING-028": dict(attribute_claim=True),
        "GROUNDING-029": dict(c1_eligible=True, predicate="failed"),
        "GROUNDING-030": dict(c1_eligible=False),
    }

    def score_finalize(self, case: Case, records: dict) -> dict:
        rec = records.get(case.id)
        srec = records.get(case.id + "#search")
        checks: list[dict] = []
        res: dict = {"checks": checks, "expected": self.EXPECT.get(case.id, {})}
        if srec is None or srec.get("status") != 200:
            res.update(status=ERROR, classification="INFRASTRUCTURE_ERROR", detail="search before finalize failed: "
                       + str((srec or {}).get("status")) + " " + str(((srec or {}).get("body") or {}).get("title")))
            return res
        if rec is None or rec.get("status") == 0:
            res.update(status=ERROR, classification="INFRASTRUCTURE_ERROR", detail=(rec or {}).get("error", "no response"))
            return res
        mut = rec.get("mutation", {})
        res["mutation"] = mut
        res["restored"] = rec.get("restored")
        exp = self.EXPECT[case.id]
        body = rec.get("body") or {}
        res["actual"] = {"http": rec["status"], "items": body.get("items"), "values": body.get("values"),
                         "predicates": body.get("predicates")}
        if not _check(checks, "finalize HTTP 200", rec["status"] == 200, f"HTTP {rec['status']} {body.get('title')}"):
            res["status"] = FAIL
            res["autoClassification"] = "UNTRIAGED"
            return res
        items = {i["ref"]: i for i in body["items"]}
        values = {v["ref"]: v for v in body["values"]}
        if exp.get("attribute_claim"):
            res["status"] = SKIPPED
            res["reason"] = ("material claim: finalize rechecks items, prices, stock and typed comparisons only; an attribute "
                             "claim in prose is checked only by the LLM critic (live-run plan). Finalize output recorded.")
            return res
        if "c1_eligible" in exp:
            _check(checks, f"c1 eligible after change = {exp['c1_eligible']}", (items["c1"]["status"] == "eligible") == exp["c1_eligible"],
                   items["c1"]["status"])
        _check(checks, "c2 (unchanged) stays eligible", items["c2"]["status"] == "eligible", items["c2"]["status"])
        if "price" in exp:
            st, val = exp["price"]
            v = values["c1.v1.price"]
            _check(checks, f"c1 price status {st}" + (f" value {val}" if val else ""),
                   v["status"] == st and (val is None or Decimal(v["value"]) == Decimal(val)), f"{v['status']} {v.get('value')}")
        if "regular" in exp:
            st, val = exp["regular"]
            v = values["c1.v1.regularPrice"]
            _check(checks, f"c1 regular price {st} {val}", v["status"] == st and Decimal(v["value"]) == Decimal(val), f"{v['status']} {v.get('value')}")
        if "predicate" in exp:
            p = {x["id"]: x for x in body["predicates"]}.get("p1")
            _check(checks, f"comparison c1 < c2 verdict {exp['predicate']}", p is not None and p["verdict"] == exp["predicate"], str(p))
        _check(checks, "change applied through ProductService", mut.get("applied") is True, str(mut.get("detail")))
        _check(checks, "restored to R2.2 after the call", rec.get("restored") is True, str(rec.get("restoreError")))
        control = rec.get("control") or {}
        c_items = {i["ref"]: i["status"] for i in control.get("items", [])}
        _check(checks, "control after restore: both items eligible again",
               rec.get("controlStatus") == 200 and c_items == {"c1": "eligible", "c2": "eligible"}, str(c_items))
        if "predicate" in exp:
            cp = {x["id"]: x for x in control.get("predicates", [])}.get("p1")
            _check(checks, "control after restore: comparison verified again", cp is not None and cp["verdict"] == "verified", str(cp))
        res["status"] = PASS if all(c["ok"] for c in checks) else FAIL
        if res["status"] == FAIL:
            res["autoClassification"] = "UNTRIAGED"
        return res

    # --------------------------------------------------------------------------------------------------- probes

    @staticmethod
    def probe_summary(records: dict) -> list[dict]:
        out = []
        for rid, rec in sorted(records.items()):
            if not rid.startswith("PROBE-"):
                continue
            body = rec.get("body") if isinstance(rec.get("body"), dict) else {}
            item = {"id": rid, "http": rec.get("status"), "code": body.get("code"), "path": body.get("path"),
                    "title": body.get("title"), "status": body.get("status"), "warnings": body.get("warnings")}
            if isinstance(body.get("coverage"), dict):
                item["eligibleProducts"] = body["coverage"].get("structuredEligibleProducts")
            if isinstance(body.get("normalizedIntent"), dict):
                item["requirements"] = [
                    {"key": r["key"], "op": r["operator"], "quote": r["source"]["quote"], "origin": r["source"].get("origin"),
                     "messageId": r["source"].get("messageId")}
                    for b in body["normalizedIntent"]["branches"] for r in b["requirements"]]
                item["responseKeys"] = sorted(body.keys())
            if isinstance(body.get("items"), list):
                item["items"] = [{"productId": i.get("productId"), "availability": i.get("availability"), "name": i.get("nameHe")} for i in body["items"]]
            out.append(item)
        return out

    def score(self, cases: list[Case], records: dict) -> list[dict]:
        triage = load_triage()
        out = []
        for case in cases:
            base = {"id": case.id, "title": case.title, "layer": case.layer, "stage": case.stage, "priority": case.priority,
                    "severity": case.severity, "method": case.method}
            if case.layer == "conversation":
                res = self.score_conversation(case, records)
                res["kind"] = "refine-chain (ideal tool calls)"
            elif case.layer == "grounding" and "mutation" in case.raw:
                res = self.score_finalize(case, records)
                res["kind"] = "finalize under data change"
            elif case.layer == "semantic-hybrid" and case.query is not None:
                res = self.base.score_set(case, records.get(case.id))
                res["kind"] = "semantic eligible pool (hard filters only; ranking not run)"
            else:
                continue
            res = base | res
            if res["status"] == ERROR:
                res.setdefault("classification", "INFRASTRUCTURE_ERROR")
            if res["status"] == FAIL:
                t = triage.get(case.id)
                res["classification"] = t["classification"] if t else res.get("autoClassification", "UNTRIAGED")
                res["classificationSource"] = "triage.json" if t else "automatic rule"
            out.append(res)
        return out
