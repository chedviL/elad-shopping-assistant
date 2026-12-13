"""Per identical scenario: G5 (cff685e) vs G6 (abc5a66) vs final (87d0a8f). No overall fallback rate across different samples.

    uv run python final-87d0a8f/compare_final.py      # from evaluation/: writes final-87d0a8f/compare-final.json
"""
import json
import statistics as st
from collections import Counter, defaultdict
from pathlib import Path

RUNS = {
    "G5": ("after-g6/baseline-rescored/auto.json", "baseline-g5/live/run-20261211/labels.json"),
    "G6": ("after-g6/live/run-20261213/auto.json", "after-g6/live/run-20261213/labels.json"),
    "final": ("final-87d0a8f/live/auto.json", "final-87d0a8f/live/labels.json"),
}
# G6 regression ids that carry the same message as the focused ids
ALIAS = {"REG-S6-SEASON-WINTER": "SEASON-SUIT-WINTER", "REG-F9-HOMEWORK": "ELAD-HOMEWORK"}


def pct(v, p):
    v = sorted(v)
    return round(v[min(len(v) - 1, round(p / 100 * (len(v) - 1)))] / 1000, 2) if v else None


def load(auto, labels):
    a = json.loads(Path(auto).read_text(encoding="utf-8"))
    lab = json.loads(Path(labels).read_text(encoding="utf-8"))["turns"]
    out = defaultdict(list)
    for t in a:
        sid = ALIAS.get(t["scenario"], t["scenario"])
        out[(sid, t["turn"])].append(t | {"label": lab.get(t["key"], {})})
    return out


def main():
    data = {k: load(*v) for k, v in RUNS.items()}
    focus = json.loads(Path("final-87d0a8f/focused-scenarios.json").read_text(encoding="utf-8"))["scenarios"]
    rows = []
    for s in focus:
        for ti in range(1, len(s["turns"]) + 1):
            key = (s["id"], ti)
            row = {"scenario": s["id"], "turn": ti}
            for run, d in data.items():
                ts = d.get(key, [])
                row[run] = {"n": len(ts), "routes": dict(Counter(t["verification"] for t in ts)),
                            "outcomes": dict(Counter(t["label"].get("outcome") for t in ts)),
                            "fallbackReasons": dict(Counter(t["fallbackReason"] for t in ts if t["fallbackReason"])),
                            "turnMsMedian": round(st.median([t["timing"]["turnMs"] for t in ts if t["timing"]["turnMs"]])) if ts else None,
                            "costMedian": round(st.median([t["costUsd"] or 0 for t in ts]), 4) if ts else None,
                            "modelCalls": round(st.mean([t["modelCalls"] for t in ts]), 2) if ts else None}
            rows.append(row)

    def summary(run, only_shared):
        ts = []
        for r in rows:
            if only_shared and not all(r[x]["n"] for x in ("G5", "G6", "final")):
                continue
            ts += data[run].get((r["scenario"], r["turn"]), [])
        search = [t for t in ts if t["tools"]]
        fb = [t for t in search if t["verification"] == "fallback"]
        lab = Counter(t["label"].get("outcome") for t in ts)
        return {"turns": len(ts), "outcomes": dict(lab), "fallback": f"{len(fb)}/{len(search)}",
                "fallbackReasons": dict(Counter(t["fallbackReason"] for t in fb)),
                "commercialCardErrors": sum("card_price_not_sku_price" in t["autoFlags"] for t in ts),
                "mustViolations": sum("must_violation" in t["label"].get("errors", []) for t in ts),
                "turnMs": {"p50": pct([t["timing"]["turnMs"] for t in ts if t["timing"]["turnMs"]], 50),
                           "p95": pct([t["timing"]["turnMs"] for t in ts if t["timing"]["turnMs"]], 95)},
                "stageMsMedian": {k: round(st.median([t["timing"][k] or 0 for t in ts])) for k in
                                  ("intentMs", "draftMs", "criticMs", "toolMs", "embeddingMs", "finalizeMs")} if ts else None,
                "modelCallsPerTurn": round(st.mean([t["modelCalls"] for t in ts]), 2) if ts else None,
                "tokensPerTurn": {k: round(st.mean([t["tokens"][k] for t in ts])) for k in ("prompt", "output", "cacheRead")} if ts else None,
                "costUsd": round(sum(t["costUsd"] or 0 for t in ts), 4)}

    shared_ids = sorted({r["scenario"] for r in rows if all(r[x]["n"] for x in ("G5", "G6", "final"))})
    out = {"sharedScenarios": shared_ids,
           "summarySharedTurns": {run: summary(run, True) for run in RUNS},
           "summaryAllFocused": {"final": summary("final", False)},
           "perScenario": rows}
    Path("final-87d0a8f/compare-final.json").write_text(json.dumps(out, ensure_ascii=False, indent=1), encoding="utf-8")
    for run in RUNS:
        s = out["summarySharedTurns"][run]
        print(run, s["turns"], s["outcomes"], "fallback", s["fallback"], s["fallbackReasons"], "p50/p95", s["turnMs"],
              "calls", s["modelCallsPerTurn"], "cost", s["costUsd"])
    print("shared:", shared_ids)
    for r in rows:
        print(f"{r['scenario'] + ':t' + str(r['turn']):<28}" + " | ".join(
            f"{run} {r[run]['routes']} {r[run]['outcomes']}" for run in RUNS if r[run]["n"]))


if __name__ == "__main__":
    main()
