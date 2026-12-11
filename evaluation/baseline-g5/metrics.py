"""Aggregates the G5 baseline metrics from its three non-paid sources into metrics.json (re-runnable for before/after).

  python baseline-g5/metrics.py <reports/<run-id>/report.json> <grounding.json> <replay-labels.json> <out metrics.json>

Every metric carries: value, numerator/denominator, source of truth, what was run, and its status
(measured | measured-replay | partial | not-measurable-without-live-run).
"""
from __future__ import annotations

import json
import sys
from collections import Counter
from pathlib import Path


def ratio(n: int, d: int) -> float | None:
    return round(n / d, 4) if d else None


def m(value, num, den, source, status, note=""):
    return {"value": value, "numerator": num, "denominator": den, "source": source, "status": status, "note": note}


def main(report_path: Path, grounding_path: Path, labels_path: Path, out: Path) -> None:
    rep = json.loads(report_path.read_text(encoding="utf-8"))
    g = json.loads(grounding_path.read_text(encoding="utf-8"))
    labels = json.loads(labels_path.read_text(encoding="utf-8"))["turns"]
    cases = rep["cases"]

    def layer(pred):
        sel = [c for c in cases if pred(c)]
        st = Counter(c["status"] for c in sel)
        return sel, st

    structured, s_st = layer(lambda c: c["stage"] in ("G1", "G2"))
    conv, c_st = layer(lambda c: c["layer"] == "conversation")
    fin, f_st = layer(lambda c: c["layer"] == "grounding" and c.get("kind") == "finalize under data change")
    pools, p_st = layer(lambda c: c["layer"] == "semantic-hybrid" and c.get("kind", "").startswith("semantic eligible"))
    turns = [t for c in conv for t in c.get("turns", [])]
    t_st = Counter(t["status"] for t in turns)
    sets = [c for c in structured if c.get("kind") == "set" and c["status"] in ("PASS", "FAIL")]
    exact = [c for c in sets if all(ch["ok"] for ch in c["checks"] if ch["name"].startswith("exact"))]
    facts_bad = sum(1 for c in cases for ch in c.get("checks", []) if "catalog" in ch["name"] and not ch["ok"])

    pkg = g["packageCases"]
    rejects = [f for c in pkg if c["label"] == "reject" for f in c["forms"].values()]
    accepts = [f for c in pkg if c["label"] == "accept" for f in c["forms"].values()]
    caught = sum(f["outcome"] == "CAUGHT_BY_CODE" for f in rejects)
    false_block = sum(f["outcome"] == "FALSE_BLOCK" for f in accepts)
    patterns = g["patterns"]

    lt = labels
    n = len(lt)
    search_turns = [t for t in lt if t["id"] != "G4"]
    no_match = [t for t in lt if t["outcome"] in ("correct_no_match", "wrong_no_match")]
    metrics = {
        "productCommit": rep["system"].get("productionCodeBase"), "evalCommit": rep["system"].get("gitCommit"),
        "run": rep["runId"],
        "deterministic": {
            "structuredCases": m(s_st.get("PASS", 0), s_st.get("PASS", 0), sum(s_st[k] for k in ("PASS", "FAIL", "ERROR")),
                                 "package expected-results + independent cross-oracle", "measured", dict(s_st)),
            "exactSetCorrectness": m(ratio(len(exact), len(sets)), len(exact), len(sets), "package truth sets (re-derived)", "measured"),
            "factErrorsInShownResults": m(facts_bad, facts_bad, None, "R2.2 catalog file", "measured", "price/stock/sale facts of every shown SKU"),
            "refineTurns": m(ratio(t_st.get("PASS", 0), sum(t_st.values()) - t_st.get("SKIPPED", 0)), t_st.get("PASS", 0),
                             sum(t_st.values()) - t_st.get("SKIPPED", 0), "independent cross-oracle on the expected state",
                             "measured", f"ideal tool calls; {dict(t_st)}"),
            "conversationCases": m(c_st.get("PASS", 0), c_st.get("PASS", 0), len(conv), "as above", "measured", dict(c_st)),
            "finalizeUnderDataChange": m(f_st.get("PASS", 0), f_st.get("PASS", 0), len(fin) - f_st.get("SKIPPED", 0),
                                         "documented meaning of each change", "measured", dict(f_st)),
            "semanticEligiblePools": m(p_st.get("PASS", 0), p_st.get("PASS", 0), len(pools), "package truth sets", "measured",
                                       "hard-filter pool only; ranking not run"),
        },
        "answerLayerOffline": {
            "wrongDraftsCaughtByCodeAlone": m(ratio(caught, len(rejects)), caught, len(rejects), "package grounding verdicts",
                                              "measured-replay", "critic absent: the rest depends on the LLM critic"),
            "correctDraftsFalselyBlockedByCode": m(false_block, false_block, len(accepts), "package grounding verdicts", "measured-replay",
                                                   "literal typed prices are blocked by design and not counted here"),
            "auditPatternChecks": m(Counter(p["status"] for p in patterns), None, len(patterns), "product code + catalog", "measured-replay"),
        },
        "replayLabels": {
            "turns": n,
            "intentCorrect": m(ratio(sum(t["intent"] == "correct" for t in lt), n), sum(t["intent"] == "correct" for t in lt), n,
                               "single grader vs catalog", "measured-replay"),
            "preferenceAsMustRate": m(ratio(sum(t["constraints"] == "preference_as_must" for t in search_turns), len(search_turns)),
                                      sum(t["constraints"] == "preference_as_must" for t in search_turns), len(search_turns),
                                      "single grader", "measured-replay"),
            "wrongNoMatchRate": m(ratio(sum(t["outcome"] == "wrong_no_match" for t in no_match), len(no_match)),
                                  sum(t["outcome"] == "wrong_no_match" for t in no_match), len(no_match),
                                  "independent oracle (alternatives exist under the customer's real need)", "measured-replay"),
            "turnsWithWrongFact": m(ratio(sum(t["factual"] == "wrong" for t in lt), n), sum(t["factual"] == "wrong" for t in lt), n,
                                    "catalog", "measured-replay", "includes invented no-match alternatives and the card SKU/price mix"),
            "usefulCorrectRate": m(ratio(sum(t["outcome"] == "useful_correct" for t in lt), n), sum(t["outcome"] == "useful_correct" for t in lt), n,
                                   "single grader", "measured-replay"),
            "verifiedButWrongFact": m(ratio(sum(t["productVerification"] == "verified" and t["factual"] == "wrong" for t in lt),
                                            sum(t["productVerification"] == "verified" for t in lt)),
                                      sum(t["productVerification"] == "verified" and t["factual"] == "wrong" for t in lt),
                                      sum(t["productVerification"] == "verified" for t in lt),
                                      "independent label vs the product verifier's own decision", "measured-replay",
                                      "the verifier is evaluated, not used as the truth label"),
            "fallbackRate": m(ratio(sum(t["naturalness"] == "template" for t in lt), n), sum(t["naturalness"] == "template" for t in lt), n,
                              "product trace", "measured-replay"),
        },
        "notMeasurableWithoutLiveRun": [
            "intent accuracy on the package G0 set", "must-omission / invented-requirement rates at scale",
            "critic catch rate and false-block rate on natural drafts", "semantic P@K / NDCG@K", "run-to-run variance",
            "multi-turn quality with the real model", "latency and cost under the sample (only replay p50/p95 known)",
        ],
    }
    out.write_text(json.dumps(metrics, ensure_ascii=False, indent=1, default=str), encoding="utf-8")
    print(json.dumps(metrics["deterministic"], ensure_ascii=False, default=str)[:1500])


if __name__ == "__main__":
    main(*(Path(a) for a in sys.argv[1:5]))
