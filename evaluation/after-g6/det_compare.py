"""Merges the batched deterministic G6 runs (memory forced batches) and compares them case by case with the G5 baseline.

    uv run python after-g6/det_compare.py        # from evaluation/: writes after-g6/deterministic/compare.json + .md

Status and triage class come from each run's own results.json (scored by the unchanged evaluator). Decision-driven
changes are separated: S5 (owner decision) via after-g6/s5-overlay.json and the conversation sets verified there;
S6 (season meaning, a build-session change NOT in the owner's decision list) reported on its own.
"""

from __future__ import annotations

import json
import sys
from collections import Counter
from pathlib import Path

BASELINE = "20261211-122452-g5"
RUNS = ["20261212-220823-g5", "20261212-221114-g5", "20261212-221312-g5", "20261212-221442-g5",  # attribute (4 chunks)
        "20261212-220459-g5",  # structured-search + smoke
        "20261212-220635-g5"]  # conversation + grounding + semantic-hybrid
# Independently verified (after-g6/s5_overlay.py + live/oracle.py, 2026-12-13): the G6 sets equal the decision's sets.
DECISION = {
    "CONVERSATION-006": ("relativePrice", "t3 now implemented (needs a displayed-product reference); the G5 executor sends none -> 422 "
                                          "reference_required. Harness predates the capability; covered live instead"),
    "SMOKE-012": ("S5", "color eq blue -> blue family: 154 products / 498 SKUs = independent overlay"),
    "SMOKE-024": ("S5", "red M | blue L -> families: 41 / 55 = independent overlay"),
    "CONVERSATION-001": ("S5", "t3 'בעצם כחול': blue family, 10 bags = independent oracle (was no_matches)"),
    "CONVERSATION-005": ("S5", "t3 'הלבן חובה': white family, 3 running shoes = independent oracle"),
    "CONVERSATION-020": ("S5", "t3 'שחור או כחול': black + blue family, 5 coats = independent oracle"),
    "ATTRIBUTE-034": ("S6", "season contains winter now includes all_season: 203 / 1320 = independent oracle; "
                            "S6 is a build-session change, not one of the owner's decisions S1/S3/S4/S5"),
}


def cases(run: str) -> dict[str, dict]:
    r = json.loads(Path(f"reports/{run}/results.json").read_text(encoding="utf-8"))
    return {c["id"]: c for c in r["cases"]}


def main() -> None:
    global RUNS
    if "--runs" in sys.argv:  # G7 and later: another set of batch runs, written to --out
        RUNS = sys.argv[sys.argv.index("--runs") + 1].split(",")
    dest = Path(sys.argv[sys.argv.index("--out") + 1]) if "--out" in sys.argv else Path("after-g6/deterministic")
    base = cases(BASELINE)
    after: dict[str, dict] = {}
    for run in RUNS:
        for cid, c in cases(run).items():
            if c["status"] not in ("ERROR",) or cid not in after:
                after[cid] = c | {"run": run}
    rows = []
    for cid in sorted(set(base) | set(after)):
        b, a = base.get(cid), after.get(cid)
        bs, as_ = (b or {}).get("status"), (a or {}).get("status")
        kind = "same"
        if bs != as_:
            if cid in DECISION:
                kind = f"decision-{DECISION[cid][0]}"
            elif bs == "PASS":
                kind = "REGRESSION"
            elif as_ == "PASS":
                kind = "FIXED"
            else:
                kind = "changed"
        rows.append({"id": cid, "layer": (a or b)["layer"], "before": bs, "after": as_,
                     "afterClass": (a or {}).get("classification"), "kind": kind,
                     "note": DECISION.get(cid, ("", ""))[1], "run": (a or {}).get("run")})
    executed = [r for r in rows if r["after"] not in (None, "SKIPPED", "ERROR")]
    exact_before = [r for r in rows if r["before"] == "PASS"]
    out = {"baseline": BASELINE, "runs": RUNS, "kinds": dict(Counter(r["kind"] for r in rows)),
           "statusBefore": dict(Counter(r["before"] for r in rows)), "statusAfter": dict(Counter(r["after"] for r in rows)),
           "baselinePassStillPass": f"{sum(r['after'] == 'PASS' for r in exact_before)}/{len(exact_before)}",
           "baselinePassChangedByDecision": [r["id"] for r in exact_before if r["kind"].startswith("decision")],
           "regressions": [r for r in rows if r["kind"] == "REGRESSION"],
           "fixed": [r for r in rows if r["kind"] == "FIXED"],
           "afterNotPass": [r for r in executed if r["after"] != "PASS"],
           "rows": rows}
    dest.mkdir(parents=True, exist_ok=True)
    (dest / "compare.json").write_text(json.dumps(out, ensure_ascii=False, indent=1, default=str), encoding="utf-8")
    print(json.dumps({k: out[k] for k in ("kinds", "statusBefore", "statusAfter", "baselinePassStillPass",
                                          "baselinePassChangedByDecision")}, ensure_ascii=False, indent=1))
    for r in out["regressions"] + out["fixed"] + out["afterNotPass"]:
        print(r["kind"], r["id"], r["before"], "->", r["after"], r["afterClass"], r["note"][:90])


if __name__ == "__main__":
    main()
