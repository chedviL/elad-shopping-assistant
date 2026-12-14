"""Per identical scenario+turn: G5 (cff685e) vs G6 (abc5a66) vs final (87d0a8f) vs G7 (50ab5dd).
Summaries only over turns present in BOTH runs being compared (no rates across different samples).

    uv run python g7-50ab5dd/compare_g7.py      # from evaluation/: writes g7-50ab5dd/compare-g7.json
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
G7 = [("g7-50ab5dd/live/p1a/auto.json", "g7-50ab5dd/live/p1a/labels.json"),
      ("g7-50ab5dd/live/p1b/auto.json", "g7-50ab5dd/live/p1b/labels.json")]
ALIAS = {"REG-S6-SEASON-WINTER": "SEASON-SUIT-WINTER", "REG-F9-HOMEWORK": "ELAD-HOMEWORK"}
GOOD = {"good": 2, "acceptable": 1, "partial": 0, "fail": -1}


def pct(v, p):
    v = sorted(v)
    return round(v[min(len(v) - 1, round(p / 100 * (len(v) - 1)))] / 1000, 2) if v else None


def load(pairs):
    out = defaultdict(list)
    for auto, labels in pairs:
        a = json.loads(Path(auto).read_text(encoding="utf-8"))
        lab = json.loads(Path(labels).read_text(encoding="utf-8"))["turns"]
        for t in a:
            out[(ALIAS.get(t["scenario"], t["scenario"]), t["turn"])].append(t | {"label": lab.get(t["key"], {})})
    return out


def summary(ts):
    search = [t for t in ts if t["tools"]]
    fb = [t for t in search if t["verification"] == "fallback"]
    tm = [t["timing"]["turnMs"] for t in ts if t["timing"]["turnMs"]]
    return {"turns": len(ts), "outcomes": dict(Counter(t["label"].get("outcome") for t in ts)),
            "fallback": f"{len(fb)}/{len(search)}", "fallbackReasons": dict(Counter(t["fallbackReason"] for t in fb)),
            "unnecessaryFallback": sum("unnecessary_fallback" in t["label"].get("errors", []) for t in ts),
            "commercialCardErrors": sum("card_price_not_sku_price" in t["autoFlags"] for t in ts),
            "mustViolations": sum("must_violation" in t["label"].get("errors", []) for t in ts),
            "turnMs": {"p50": pct(tm, 50), "p95": pct(tm, 95)},
            "stageMsMedian": {k: round(st.median([t["timing"].get(k) or 0 for t in ts])) for k in
                              ("intentMs", "draftMs", "criticMs", "toolMs", "embeddingMs", "finalizeMs")} if ts else None,
            "modelCallsPerTurn": round(st.mean([t["modelCalls"] for t in ts]), 2) if ts else None,
            "costPerTurnUsd": round(st.mean([t["costUsd"] or 0 for t in ts]), 4) if ts else None}


def score(ts):
    v = [GOOD[t["label"]["outcome"]] for t in ts if t["label"].get("outcome") in GOOD]
    return round(st.mean(v), 2) if v else None


def main():
    data = {k: load([v]) for k, v in RUNS.items()}
    data["G7"] = load(G7)
    keys = sorted(data["G7"])
    rows, pair = [], {}
    for k in keys:
        row = {"scenario": k[0], "turn": k[1]}
        for run, d in data.items():
            ts = d.get(k, [])
            if ts:
                row[run] = {"n": len(ts), "routes": dict(Counter(t["verification"] for t in ts)),
                            "outcomes": dict(Counter(t["label"].get("outcome") for t in ts)), "score": score(ts),
                            "fallbackReasons": dict(Counter(t["fallbackReason"] for t in ts if t["fallbackReason"]))}
        rows.append(row)
    for base in ("G5", "G6", "final"):
        shared = [k for k in keys if data[base].get(k)]
        better = [f"{a}:t{b}" for a, b in shared if (score(data["G7"][(a, b)]) or 0) > (score(data[base][(a, b)]) or 0)]
        worse = [f"{a}:t{b}" for a, b in shared if (score(data["G7"][(a, b)]) or 0) < (score(data[base][(a, b)]) or 0)]
        pair[f"G7_vs_{base}"] = {"sharedTurns": len(shared),
                                 base: summary([t for k in shared for t in data[base][k]]),
                                 "G7": summary([t for k in shared for t in data["G7"][k]]),
                                 "G7better": better, "G7worse": worse}
    out = {"pairs": pair, "G7all": summary([t for k in keys for t in data["G7"][k]]), "perTurn": rows}
    Path("g7-50ab5dd/compare-g7.json").write_text(json.dumps(out, ensure_ascii=False, indent=1), encoding="utf-8")
    for name, p in pair.items():
        b = name.split("_vs_")[1]
        print(f"== {name}: shared {p['sharedTurns']}")
        for r in (b, "G7"):
            s = p[r]
            print(f"  {r:<6} {s['outcomes']} fb {s['fallback']} unn {s['unnecessaryFallback']} p50/p95 {s['turnMs']} calls {s['modelCallsPerTurn']} $/turn {s['costPerTurnUsd']} {s['fallbackReasons']}")
        print("  better:", p["G7better"]); print("  worse:", p["G7worse"])


if __name__ == "__main__":
    main()
