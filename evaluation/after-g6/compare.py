"""Before/After comparison of two scored live runs (no network, no model).

    uv run python after-g6/compare.py <before scored dir> <after scored dir> [--out after-g6/compare.md]

Each directory holds auto.json (+ metrics.json when labelled) written by live/score_live.py. The baseline is always read from
a re-scored copy (score_live.py <baseline run> --out after-g6/baseline-rescored --metrics) so both sides use the same
automatic checks; the baseline's committed files are never rewritten. Only turns present on both sides (same phase,
scenario, repeat, turn) enter the paired comparison; regression-only turns are reported separately.
"""

from __future__ import annotations

import json
import sys
from collections import Counter
from pathlib import Path
from statistics import median

PAIRED_PHASES = ("smoke", "main", "supplement")
HOMEWORK = ("ELAD-HOMEWORK", "REG-F9-HOMEWORK")


def load(d: Path) -> tuple[dict[str, dict], dict | None]:
    rows = {a["key"]: a for a in json.loads((d / "auto.json").read_text(encoding="utf-8"))}
    m = d / "metrics.json"
    return rows, json.loads(m.read_text(encoding="utf-8")) if m.exists() else None


def pct(values: list[float], p: int) -> float | None:
    if not values:
        return None
    v = sorted(values)
    return round(v[min(len(v) - 1, round(p / 100 * (len(v) - 1)))], 1)


def side(rows: list[dict]) -> dict:
    search = [a for a in rows if a["tools"]]
    conv = [a for a in rows if not a["tools"]]
    fb = [a for a in search if a["verification"] == "fallback"]
    refs = [a for a in rows if a.get("reference")]
    hw = [a for a in rows if a["scenario"] in HOMEWORK]
    tech = [a for a in rows if a["error"] or a["replyKind"] == "technical_error"]
    lat = lambda k, xs: {"p50": pct([a["timing"][k] for a in xs if a["timing"].get(k) is not None], 50),  # noqa: E731
                         "p95": pct([a["timing"][k] for a in xs if a["timing"].get(k) is not None], 95)}
    return {
        "turns": len(rows),
        "verification": dict(Counter(a["verification"] or "-" for a in rows)),
        "fallbackRate": f"{len(fb)}/{len(search)}" + (f" ({100 * len(fb) / len(search):.1f}%)" if search else ""),
        "fallbackReasons": dict(Counter(a["fallbackReason"] for a in fb)),
        "noMatches": sum(a["resultStatus"] == "no_matches" for a in rows),
        "autoFlags": dict(Counter(f for a in rows for f in a["autoFlags"])),
        "referencesResolved": f"{sum(a['reference']['ok'] is True for a in refs)}/{len(refs)}",
        "homeworkAnswered": f"{sum(a['replyKind'] == 'answer' and a['resultStatus'] == 'success' for a in hw)}/{len(hw)}",
        "technicalFailures": len(tech),
        "conversational": {"turns": len(conv), "criticCalls": sum(a["criticCalled"] for a in conv),
                           "modelCallsPerTurn": round(sum(a["modelCalls"] for a in conv) / len(conv), 2) if conv else None},
        "contextParityDiffs": sum(1 for a in rows if a.get("contextParity") and not a["contextParity"]["ok"]),
        "latencyMs": {k: lat(k, [a for a in rows if not a["error"]]) for k in
                      ("turnMs", "intentMs", "draftMs", "criticMs", "toolMs", "embeddingMs", "codeChecksMs", "finalizeMs",
                       "publicMs", "dotnetOverheadMs")},
        "latencyByRoute": {r: lat("turnMs", xs) for r, xs in {
            "conversational": conv, "fallback": fb,
            "verified/repaired": [a for a in search if a["verification"] in ("verified", "repaired")]}.items()},
        "costUsd": {"total": round(sum(a["costUsd"] or 0 for a in rows), 4),
                    "perTurnP50": round(median([a["costUsd"] or 0 for a in rows]), 4) if rows else None,
                    "modelCallsPerTurn": round(sum(a["modelCalls"] for a in rows) / len(rows), 2) if rows else None,
                    "promptTokensPerTurn": round(sum(a["tokens"]["prompt"] for a in rows) / len(rows)) if rows else None,
                    "outputTokensPerTurn": round(sum(a["tokens"]["output"] for a in rows) / len(rows)) if rows else None},
    }


def variance(rows: list[dict]) -> dict:
    groups: dict[tuple, list[dict]] = {}
    for a in rows:
        if a["phase"] == "main":
            groups.setdefault((a["scenario"], a["turn"]), []).append(a)
    out = {}
    for (sc, t), xs in sorted(groups.items()):
        if len(xs) > 1:
            out[f"{sc}:t{t}"] = {"routes": dict(Counter(a["verification"] for a in xs)),
                                 "distinctToolArgs": len({json.dumps([(x["name"], x["args"]) for x in a["tools"]], sort_keys=True,
                                                                     ensure_ascii=False) for a in xs})}
    return out


def labelled(m: dict | None) -> dict | None:
    if not m or "quality" not in m:
        return None
    q = m["quality"]
    return {k: q[k] for k in ("outcomeByLevel", "intent", "errorTaxonomy", "failingStage", "verifiedButWrong", "fallback")}


def main() -> None:
    before_dir, after_dir = Path(sys.argv[1]), Path(sys.argv[2])
    out = Path(sys.argv[sys.argv.index("--out") + 1]) if "--out" in sys.argv else after_dir / "compare.json"
    b_rows, b_m = load(before_dir)
    a_rows, a_m = load(after_dir)
    paired = sorted(k for k in b_rows if k in a_rows and k.split(":")[0] in PAIRED_PHASES)
    only_before = sorted(k for k in b_rows if k not in a_rows)
    regression = [a for k, a in a_rows.items() if k.startswith("regression:")]
    result = {
        "paired": {"turns": len(paired), "missingInAfter": only_before,
                   "before": side([b_rows[k] for k in paired]), "after": side([a_rows[k] for k in paired]),
                   "varianceBefore": variance([b_rows[k] for k in paired]), "varianceAfter": variance([a_rows[k] for k in paired])},
        "regression": side(regression) if regression else None,
        "labelled": {"before": labelled(b_m), "after": labelled(a_m),
                     "note": "manual labels (same taxonomy and method, labels.json per run); compare only when both exist"},
    }
    out.write_text(json.dumps(result, ensure_ascii=False, indent=1), encoding="utf-8")
    b, a = result["paired"]["before"], result["paired"]["after"]
    print(f"paired turns: {len(paired)} (missing in after: {len(only_before)})")
    for k in ("fallbackRate", "noMatches", "referencesResolved", "homeworkAnswered", "technicalFailures", "contextParityDiffs"):
        print(f"  {k:<20} {str(b[k]):<22} -> {a[k]}")
    print(f"  {'turnMs p50/p95':<20} {b['latencyMs']['turnMs']} -> {a['latencyMs']['turnMs']}")
    print(f"  {'cost total':<20} {b['costUsd']['total']} -> {a['costUsd']['total']}")


if __name__ == "__main__":
    main()
