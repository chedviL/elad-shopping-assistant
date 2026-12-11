"""Run reports: one structured JSON (stable keys, comparable across runs/versions/providers) and one readable Markdown."""
from __future__ import annotations

import json
import math
from collections import Counter, defaultdict
from pathlib import Path

from .scoring import ERROR, FAIL, NOT_IMPLEMENTED, PASS, SKIPPED

REPORT_SCHEMA = "elad-eval-report/1"
STATUSES = (PASS, FAIL, ERROR, SKIPPED, NOT_IMPLEMENTED)


def nearest_rank(values: list[float], pct: float) -> float | None:
    if not values:
        return None
    s = sorted(values)
    return round(s[max(1, math.ceil(pct / 100 * len(s))) - 1], 1)


def ratio(num: int, den: int) -> dict:
    return {"numerator": num, "denominator": den, "value": round(num / den, 4) if den else None}


def metrics(results: list[dict]) -> dict:
    sets = [r for r in results if r.get("kind") == "set" and r["status"] in (PASS, FAIL)]
    full = [r for r in sets if r.get("verification") == "full-set"]
    http_ok = [r for r in sets if r.get("actual", {}).get("http") == 200]
    rejects = [r for r in results if r.get("kind") == "reject" and r["status"] in (PASS, FAIL)]

    def exact(r):
        return all(c["ok"] for c in r["checks"] if c["name"] in ("exact product set", "exact SKU set"))

    def counts_ok(r):
        return all(c["ok"] for c in r["checks"] if c["name"].startswith(("product count", "SKU count")))

    out = {
        "exactSetMatch": ratio(sum(exact(r) for r in full), len(full)),
        "exactCounts": ratio(sum(counts_ok(r) for r in http_ok), len(http_ok)),
        "setCasesAcceptedByContract": ratio(len(http_ok), len(sets)),
        "invalidInputRejected": ratio(sum(r["status"] == PASS for r in rejects), len(rejects)),
        "hardConstraintViolations": sum(len(r.get("hardConstraintViolations", [])) for r in results),
        "commercialFactErrors": sum(len(r.get("commercialFactErrors", [])) for r in results),
    }
    for level in ("products", "skus"):
        tp = sum(r["setMetrics"][level]["tp"] for r in full)
        ret = sum(r["setMetrics"][level]["returned"] for r in full)
        exp = sum(r["setMetrics"][level]["expected"] for r in full)
        out[f"{level}Precision(micro)"] = ratio(tp, ret)
        out[f"{level}Recall(micro)"] = ratio(tp, exp)
    return out


def latency(results: list[dict], records: dict[str, dict]) -> dict:
    base = [r["latencyMs"] for r in results if "latencyMs" in r]
    parts = [p["elapsedMs"] for rec in records.values() for p in rec.get("partitions", [])]
    return {
        "scope": "server-side in-process HTTP pipeline + PostgreSQL (TestServer); not end-to-end, no network, no LLM",
        "baseRequests": {"n": len(base), "p50": nearest_rank(base, 50), "p95": nearest_rank(base, 95), "max": max(base) if base else None},
        "partitionRequests": {"n": len(parts), "p50": nearest_rank(parts, 50), "p95": nearest_rank(parts, 95)},
    }


def summarize(results: list[dict]) -> dict:
    by = lambda key: {k: dict(Counter(r["status"] for r in results if r[key] == k)) for k in sorted({r[key] for r in results})}
    fails = [r for r in results if r["status"] in (FAIL, ERROR)]
    return {
        "total": len(results),
        "byStatus": {s: sum(r["status"] == s for r in results) for s in STATUSES},
        "byLayer": by("layer"), "byStage": by("stage"), "bySeverity": by("severity"), "byPriority": by("priority"),
        "failuresByClassification": dict(Counter(r.get("classification", "INFRASTRUCTURE_ERROR") for r in fails)),
        "criticalFailures": [r["id"] for r in fails if r["severity"] == "critical"],
    }


def release_decision(summary: dict) -> dict:
    blocking = [c for c, n in summary["failuresByClassification"].items() if c in ("PRODUCT_BUG", "UNTRIAGED", "INFRASTRUCTURE_ERROR", "DATA_VERSION_MISMATCH") and n]
    if blocking:
        verdict = "BLOCKED"
    elif summary["byStatus"][PASS] == 0:
        verdict = "INSUFFICIENT_EVIDENCE"
    else:
        verdict = "PASSED_FOR_EXECUTED_SCOPE"
    return {"verdict": verdict, "blockingClasses": blocking,
            "note": "Only executed cases are evidence. SKIPPED / NOT_IMPLEMENTED layers give no release evidence."}


def write(report: dict, out_dir: Path) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    (out_dir / "results.json").write_text(json.dumps(report, ensure_ascii=False, indent=1, default=str) + "\n", encoding="utf-8")
    (out_dir / "report.md").write_text(markdown(report), encoding="utf-8")


def _fmt_ratio(m: dict) -> str:
    return f"{m['numerator']}/{m['denominator']}" + (f" ({m['value']:.2%})" if m["value"] is not None else " (N/A)")


def markdown(rep: dict) -> str:
    s, res = rep["summary"], rep["cases"]
    L = [f"# דוח הערכה — {rep['runId']}", ""]
    L += [f"- **תאריך הרצה:** {rep['startedAt']} → {rep['finishedAt']}",
          f"- **מערכת נבדקת:** commit `{rep['system']['gitCommit']}` (ענף `{rep['system']['branch']}`); קוד ייצור זהה ל-commit: "
          f"{'כן' if not rep['system']['productionCodeChanges'] else 'לא — ' + ', '.join(rep['system']['productionCodeChanges'])}",
          f"- **מערך ההערכה:** {rep['package']['version']} ({rep['package']['cases']} תרחישים)",
          f"- **קטלוג:** {rep['catalog']['release']} (`{rep['catalog']['productsSha256'][:16]}…`), בסיס נתונים מתכלה (Testcontainers)",
          f"- **ספק/מודל:** {rep['provider']['llm']} — {rep['provider']['note']}",
          f"- **Suite:** `{rep['suite']}`; עומק אימות: `{rep['depth']}`; בחירה: {json.dumps(rep['selection'], ensure_ascii=False)}", ""]
    d = rep["releaseDecision"]
    L += ["## החלטה", "", f"**{d['verdict']}**" + (f" — מחלקות חוסמות: {', '.join(d['blockingClasses'])}" if d["blockingClasses"] else ""),
          "", d["note"], ""]
    crit = [r for r in res if r["status"] in (FAIL, ERROR) and r["severity"] == "critical"]
    L += ["## כשלים קריטיים (מוצגים לפני כל ממוצע)", ""]
    if crit:
        L += ["|מזהה|שכבה|סיווג|מקור הסיווג|בדיקה שנכשלה|", "|---|---|---|---|---|"]
        for r in crit:
            failed = "; ".join(f"{c['name']}: {c['detail']}" for c in r.get("checks", []) if not c["ok"])[:220]
            L.append(f"|{r['id']}|{r['layer']}|{r.get('classification', r['status'])}|{r.get('classificationSource', '')}|{failed or r.get('detail', '')}|")
    else:
        L.append("אין.")
    L += ["", "## סיכום סטטוסים", "", "|סטטוס|מספר|", "|---|---|"] + [f"|{k}|{v}|" for k, v in s["byStatus"].items()]
    L += ["", "|סיווג כשלים|מספר|", "|---|---|"] + ([f"|{k}|{v}|" for k, v in s["failuresByClassification"].items()] or ["|—|0|"])
    for title, key in (("לפי שכבה", "byLayer"), ("לפי Gate", "byStage"), ("לפי חומרה", "bySeverity")):
        L += ["", f"### {title}", "", "|" + "|".join(["", *STATUSES]) + "|", "|" + "---|" * (len(STATUSES) + 1)]
        for k, counts in s[key].items():
            L.append(f"|{k}|" + "|".join(str(counts.get(st, 0)) for st in STATUSES) + "|")
    m = rep["metrics"]
    L += ["", "## מדדים (מונה/מכנה)", "", "|מדד|תוצאה|", "|---|---|"]
    for k, v in m.items():
        L.append(f"|{k}|{_fmt_ratio(v) if isinstance(v, dict) else v}|")
    lat = rep["latency"]
    L += ["", "## זמני תגובה", "", f"היקף: {lat['scope']}", "",
          f"- בקשות בסיס: n={lat['baseRequests']['n']}, p50={lat['baseRequests']['p50']} ms, p95={lat['baseRequests']['p95']} ms, max={lat['baseRequests']['max']} ms",
          f"- בקשות מחיצה (שחזור סט מלא): n={lat['partitionRequests']['n']}, p50={lat['partitionRequests']['p50']} ms, p95={lat['partitionRequests']['p95']} ms",
          "", "## קריאות, טוקנים ועלות", "", f"- קריאות HTTP לכלים: {rep['usage']['toolHttpCalls']}",
          f"- קריאות מודל: {rep['usage']['llmCalls']}, טוקנים: {rep['usage']['tokens']}, עלות בפועל: {rep['usage']['cost']}", ""]
    L += ["## בדיקות תקינות החבילה והנתונים", "", "|סטטוס|בדיקה|פרט|", "|---|---|---|"]
    for c in rep["integrity"]:
        L.append(f"|{c['status']}|{c['name']}|{c['detail'][:200]}|")
    fails = [r for r in res if r["status"] in (FAIL, ERROR)]
    L += ["", "## צפוי מול בפועל — כל הכשלים", ""]
    if not fails:
        L.append("אין כשלים.")
    for r in fails:
        L += [f"### {r['id']} — {r['title']}", "",
              f"- שכבה/Gate/חומרה: {r['layer']} / {r['stage']} / {r['severity']}; סיווג: **{r.get('classification', r['status'])}** ({r.get('classificationSource', '')})",
              f"- צפוי: `{json.dumps(r.get('expected'), ensure_ascii=False)}`",
              f"- בפועל: `{json.dumps(r.get('actual', r.get('detail')), ensure_ascii=False)[:600]}`"]
        L += [f"- ✗ {c['name']}: {c['detail']}" for c in r.get("checks", []) if not c["ok"]]
        if r.get("triage"):
            L.append(f"- נימוק הסיווג: {r['triage'].get('rationale', '')}")
        L.append("")
    notrun = defaultdict(list)
    for r in res:
        if r["status"] in (SKIPPED, NOT_IMPLEMENTED):
            notrun[(r["status"], r.get("reason", ""))].append(r["id"])
    L += ["## לא הורצו (ואינם נספרים כהצלחה)", "", "|סטטוס|סיבה|מספר|", "|---|---|---|"]
    L += [f"|{st}|{reason}|{len(ids)}|" for (st, reason), ids in notrun.items()]
    L += ["", "## מגבלות ידועות", ""] + [f"- {x}" for x in rep["knownLimitations"]]
    executed = [r for r in res if r["status"] in (PASS, FAIL, ERROR)]
    L += ["", "<details><summary>כל התרחישים שהורצו</summary>", "", "|מזהה|סטטוס|אימות|צפוי|בפועל|ms|", "|---|---|---|---|---|---|"]
    for r in executed:
        e, a = r.get("expected", {}), r.get("actual", {})
        exp = f"{e.get('productCount')}/{e.get('skuCount')}" if "productCount" in e else "reject"
        act = (f"{a.get('productCount')}/{a.get('skuCount')}" if "productCount" in a else f"HTTP {a.get('http')} {a.get('errorCode') or ''}") if a else r.get("detail", "")
        L.append(f"|{r['id']}|{r['status']}|{r.get('verification', '')}|{exp}|{act}|{r.get('latencyMs', '')}|")
    L += ["", "</details>", ""]
    return "\n".join(L)
