"""Readable full traces of selected real G4 turns (from a run's records.json) for documentation.

uv run python -m evals.g4_chat.traces <results-folder> <output.md> E1.1,E1.2,H1.1
"""

import json
import sys
from pathlib import Path
from typing import Any


def _trace(r: dict[str, Any]) -> list[str]:
    req, resp = r["request"], r["response"]
    trace = resp["trace"]
    out = [f"## {r['scenario']}.{r['step']} — {r['kind']}", ""]
    if r.get("note"):
        out += [f"_{r['note']}_", ""]
    out.append(f"**Customer:** {r['message']}")
    if req.get("activeSearch"):
        out.append(
            f"**Trusted context — activeSearch:** `{json.dumps(req['activeSearch'], ensure_ascii=False)}`"
        )
    if req.get("displayedProducts"):
        shown = ", ".join(
            f"{d['position']}. {d['nameHe']} ({d.get('effectivePrice')})" for d in req["displayedProducts"]
        )
        out.append(f"**Trusted context — displayed products:** {shown}")
    if req.get("recentMessages"):
        out.append(f"**Trusted context — recent messages:** {len(req['recentMessages'])}")
    out.append("")
    calls = ", ".join(f"{c['outcome']} ({c['durationMs']:.0f} ms)" for c in trace["llmCalls"])
    out.append(f"**Model calls:** {calls}")
    for t in trace["toolCalls"]:
        out.append(
            f"**Tool:** `{t['name']}` → {t['status']}"
            + (f", retrieval `{t['retrievalMode']}`" if t.get("retrievalMode") else "")
        )
        out.append(f"**Arguments:** `{json.dumps(t['arguments'], ensure_ascii=False)}`")
        view = t.get("modelView") or {}
        if "error" in view:
            out.append(f"**Error returned to the model:** `{json.dumps(view['error'], ensure_ascii=False)}`")
            continue
        if "coverage" in view:
            out.append(
                f"**Result:** status `{view['status']}`, coverage `{json.dumps(view['coverage'], ensure_ascii=False)}`, warnings {view['warnings']}"
            )
        if view.get("understood"):
            understood = "; ".join(
                f'{u["field"]} {u["operator"]} {u["value"]} ({u["importance"]}, "{u["quote"]}")'
                for u in view["understood"]
            )
            out.append(f"**Understood by .NET:** {understood}")
        rows = view.get("products", []) + view.get("items", [])
        for p in rows:
            extra = p.get("matchClass") or p.get("availability", "")
            nv = f", not verified: {p['notVerified']}" if p.get("notVerified") else ""
            out.append(
                f"- {p.get('ref')} {p.get('name')} [{p.get('category')}] {p.get('price', '')} {extra}{nv}"
            )
        if t.get("ranking") and any(x.get("semanticDistance") is not None for x in t["ranking"]):
            out.append("**Ranking (telemetry, not sent to the model):**")
            for x in t["ranking"]:
                out.append(
                    f"- {x['name']} [{x['category']}] distance={x.get('semanticDistance')} S={x.get('semanticComponent')} P={x.get('preferenceComponent')} score={x.get('score')}"
                )
        if t.get("timingsMs"):
            out.append(f"**Tool timings (ms):** {t['timingsMs']}")
    out += ["", f"**Answer ({resp['replyKind']}, {resp['verification']}):** {resp['text']}", "",
            f"stop `{trace.get('stopReason')}` · {trace['totalMs']:.0f} ms · ${trace.get('costUsd') or 0:.4f}", ""]  # fmt: skip
    return out


def main() -> int:
    folder, output, keys = Path(sys.argv[1]), Path(sys.argv[2]), sys.argv[3].split(",")
    records = json.loads((folder / "records.json").read_text(encoding="utf-8"))
    by_key = {f"{r['scenario']}.{r['step']}": r for r in records}
    summary = json.loads((folder / "summary.json").read_text(encoding="utf-8"))
    lines = [f"# G4 — full traces of real requests ({summary['llm']}, run {folder.name})", "",
             "Real model, real .NET tools, R2.2 catalog in PostgreSQL. The answers are PRELIMINARY (not verified): the "
             "natural response contract and claim verification come after G0B.", ""]  # fmt: skip
    for key in keys:
        lines += _trace(by_key[key])
    output.write_text("\n".join(lines), encoding="utf-8")
    print(f"wrote {output}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
