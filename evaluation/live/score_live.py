"""Independent scoring of a live G5 run (no product code, no network, no model).

    uv run python live/score_live.py <live dir>            # from evaluation/: writes auto.json + review.md
    uv run python live/score_live.py <live dir> --metrics  # + labels.json (manual) -> metrics.json

Automatic checks against the R2.2 catalog file of the package (never against the product's verifier):
  * every card: product exists and is active, the SKU belongs to the product, card price == the SKU's effective price,
    the SKU is recommendable (active, stock >= 1);
  * every currency-marked number in the published text equals a live effective/regular price of a product on a card;
    unmatched numbers and count words are listed for the manual review;
  * stage timings, model calls, tokens and metered cost per turn.
The final judgement of each turn (intent, error taxonomy, stage of origin, outcome) is MANUAL (labels.json), recorded
against the catalog and the package intent; the product's own verification decision is kept only as an observation.
"""

from __future__ import annotations

import json
import re
import sys
from collections import Counter, defaultdict
from decimal import Decimal
from pathlib import Path
from statistics import median

sys.path.insert(0, ".")
from evalrunner.package import Package  # noqa: E402

STOCK = re.compile(r"נשאר(?:ו|ה)?\s+רק\s+(\d{1,4})|(\d{1,4})\s*(?:יחידות|זוגות במלאי|פריטים במלאי)|במלאי\s+(?:יש\s+)?(\d{1,4})")
# Pre-registered reference checks (package deltas / scenario expectations): (scenario, turn) -> (turn shown, position).
REFERENCES = {("CONVERSATION-009", 2): (1, 1), ("CONVERSATION-009", 3): (1, 2), ("SUPP-14", 3): (1, 1),
              ("REG-CONT-THANKS", 3): (1, 2), ("REG-CONT-DETAILS", 2): (1, 3), ("REG-CONT-DETAILS", 3): (1, 1)}
MONEY = re.compile(r"(\d{1,5}(?:[.,]\d{1,2})?)\s*(?:₪|ש[\"״]ח|שקל)")
COUNTS = re.compile(r"(?:מצאתי|יש|נמצאו|הנה)\s+(\d+|אחד|אחת|שני|שתי|שלוש|שלושה|ארבע|ארבעה|חמש|חמישה)\s+\S+")


def eff(v: dict) -> Decimal:
    return Decimal(v["salePrice"]) if v.get("salePrice") else Decimal(v["price"])


def pct(values: list[float], p: int, nd: int = 1) -> float | None:
    if not values:
        return None
    values = sorted(values)
    return round(values[min(len(values) - 1, round(p / 100 * (len(values) - 1)))], nd)


def load(live: Path) -> list[dict]:
    recs = []
    for phase in ("smoke", "main", "supplement", "regression"):
        f = live / f"records-{phase}.jsonl"
        if f.exists():
            recs += [json.loads(line) | {"phase": phase} for line in f.read_text(encoding="utf-8").splitlines() if line]
    return recs


def key(r: dict) -> str:
    return f"{r['phase']}:{r['scenario']}:r{r['rep']}:t{r['turn']}"


def visible(r: dict) -> tuple[str, list[dict], str | None]:
    """What the customer saw: the public Turn (G6 public mode) or, without it, the orchestrator's reply."""
    pub = r.get("public") or {}
    if pub.get("status") == 200 and isinstance(pub.get("body"), dict):
        m = pub["body"]["assistantMessage"]
        return m.get("text") or "", m.get("products") or [], m.get("kind")
    resp = r.get("response") or {}
    return resp.get("text") or "", [c for c in resp.get("products") or [] if c.get("nameHe") or not r.get("mode")], resp.get("replyKind")


def auto(r: dict, products: dict[str, dict]) -> dict:
    resp = r.get("response") or {}
    trace = resp.get("trace") or {}
    g = trace.get("grounding") or {}
    text, cards, kind = visible(r)
    card_checks, card_prices = [], set()
    for c in cards:
        p = products.get(c.get("productSlug") or "")
        v = next((v for v in (p or {}).get("variants", []) if v["sku"] == c.get("sku")), None)
        if p:
            for x in p["variants"]:
                if x["isActive"]:
                    card_prices |= {eff(x), Decimal(x["price"])}
        chk = {"slug": c.get("productSlug"), "sku": c.get("sku"), "cardPrice": c.get("effectivePrice"),
               "productActive": bool(p and p["isActive"]), "skuOfProduct": v is not None}
        if v is not None:
            chk |= {"skuPrice": str(eff(v)), "priceMatchesSku": c.get("effectivePrice") is not None
                    and Decimal(c["effectivePrice"]) == eff(v),
                    "skuRecommendable": v["isActive"] and v["stockQuantity"] >= 1, "skuStock": v["stockQuantity"],
                    "color": v.get("colorCode"), "size": v.get("sizeLabel")}
            if c.get("sizeLabel") is not None:  # G6 public card: size shown must be the SKU's
                chk["sizeMatchesSku"] = c["sizeLabel"] == v.get("sizeLabel")
        card_checks.append(chk)
    money = [m.group(1).replace(",", ".") for m in MONEY.finditer(text)]
    stocks = {x["stockQuantity"] for c in cards for p in [products.get(c.get("productSlug") or "")] if p for x in p["variants"]}
    stock_numbers = [next(g for g in m.groups() if g) for m in STOCK.finditer(text)]
    stock_unmatched = [n for n in stock_numbers if int(n) not in stocks]
    unmatched = [m for m in money if Decimal(m) not in card_prices]
    tools = []
    for t in trace.get("toolCalls") or []:
        a = t.get("arguments") or {}
        tools.append({"name": t["name"], "status": t["status"], "result": t.get("resultStatus"),
                      "mode": t.get("retrievalMode"), "error": (t.get("error") or {}).get("code"),
                      "args": {k: a[k] for k in ("search", "refine", "activeSearch", "references", "productIds", "resolveFrom")
                               if k in a} or a, "ms": round(sum((t.get("timingsMs") or {}).values()), 1)})
    calls = trace.get("llmCalls") or []
    by = defaultdict(float)
    for c in calls:
        o = c.get("outcome", "")
        by["critic" if o.startswith("audit") else "intent" if o.startswith("tool_call") else "draft"] += c.get("durationMs", 0)
    h = r.get("harness") or {}
    tok = {"prompt": sum(c.get("promptTokens") or 0 for c in calls), "output": sum(c.get("outputTokens") or 0 for c in calls),
           "cacheRead": sum(c.get("cacheReadTokens") or 0 for c in calls)}
    return {
        "key": key(r), "scenario": r["scenario"], "level": r["level"], "group": r["group"], "rep": r["rep"], "turn": r["turn"],
        "message": r["message"], "error": r.get("error"), "replyKind": kind or resp.get("replyKind"),
        "mode": r.get("mode") or "direct-legacy", "displayedList": resp.get("displayedList"),
        "contextParity": r.get("contextParity"), "publicStatus": (r.get("public") or {}).get("status"),
        "rateLimited": (r.get("public") or {}).get("rateLimited"),
        "publicTextMatchesPython": None if not r.get("public") or not resp else text == (resp.get("text") or ""),
        "stockNumbersInText": stock_numbers, "stockNumbersNotOfCards": stock_unmatched,
        "verification": resp.get("verification"), "resultStatus": resp.get("resultStatus"),
        "stopReason": trace.get("stopReason"), "fallbackReason": g.get("fallbackReason"),
        "removed": g.get("removedSegments"), "findings": [f"{f.get('source')}:{f.get('code')}" for f in g.get("findings") or []],
        "text": text, "cards": card_checks, "moneyInText": money, "moneyNotOnCards": unmatched,
        "countWords": [m.group(0) for m in COUNTS.finditer(text)], "tools": tools,
        "llmCalls": [c.get("outcome") for c in calls], "criticCalled": any(c.get("outcome", "").startswith("audit") for c in calls),
        "timing": {"turnMs": trace.get("totalMs"), "wallMs": r.get("wallMs"), "intentMs": round(by["intent"], 1),
                   "draftMs": round(by["draft"], 1), "criticMs": round(by["critic"], 1),
                   "toolMs": round(sum(t["ms"] for t in tools), 1), "embeddingMs": round(sum(h.get("embeddingMs") or []), 1),
                   "codeChecksMs": round((h.get("deterministicMs") or 0) + (h.get("fatalMs") or 0), 2),
                   "finalizeMs": round(sum(trace.get("finalizeMs") or []), 1), "catalogMs": trace.get("catalogMs"),
                   "productChecksMs": (g.get("timingsMs") or {}).get("checks"),
                   "publicMs": (r.get("public") or {}).get("publicMs"),
                   "dotnetOverheadMs": round(r["public"]["publicMs"] - r["public"]["pythonMs"], 1)
                   if (r.get("public") or {}).get("pythonMs") is not None else None},
        "modelCalls": len(calls), "meteredAnthropicCalls": (r.get("meter") or {}).get("anthropicCalls"),
        "geminiCalls": (r.get("meter") or {}).get("geminiCalls"), "tokens": tok,
        "costUsd": (r.get("meter") or {}).get("costUsd"), "traceCostUsd": trace.get("costUsd"),
        "autoFlags": [f for f, bad in (
            ("card_price_not_sku_price", any(c.get("priceMatchesSku") is False for c in card_checks)),
            ("card_sku_not_of_product", any(not c["skuOfProduct"] for c in card_checks)),
            ("card_sku_not_recommendable", any(c.get("skuRecommendable") is False for c in card_checks)),
            ("card_product_inactive", any(not c["productActive"] for c in card_checks)),
            ("card_size_not_sku_size", any(c.get("sizeMatchesSku") is False for c in card_checks)),
            ("stock_number_not_of_cards", bool(stock_unmatched)),
            ("context_parity_diff", bool(r.get("contextParity")) and not r["contextParity"]["ok"]),
            ("public_text_differs", bool(r.get("public")) and bool(resp) and (r["public"].get("status") == 200)
             and text != (resp.get("text") or "")),
            ("price_in_text_not_on_cards", bool(unmatched)),
            ("technical_error", bool(r.get("error"))),
        ) if bad],
    }


def review(rows: list[dict]) -> str:
    out = ["# Live G5 — review sheet (auto facts; labels are written in labels.json)\n"]
    for a in rows:
        out.append(f"## {a['key']} [{a['level']}] — {a['message']}")
        out.append(f"- route: kind={a['replyKind']} verification={a['verification']} result={a['resultStatus']} "
                   f"stop={a['stopReason']} fallback={a['fallbackReason']} removed={a['removed']} findings={a['findings']}")
        for t in a["tools"]:
            out.append(f"- tool {t['name']} {t['status']} {t['result']} mode={t['mode']} err={t['error']}: "
                       f"`{json.dumps(t['args'], ensure_ascii=False)[:900]}`")
        out.append(f"- llm: {a['llmCalls']} | flags: {a['autoFlags']} | money: {a['moneyInText']} | counts: {a['countWords']}")
        for c in a["cards"]:
            out.append(f"  - card {c['slug']} {c['sku']} {c['cardPrice']} (sku {c.get('skuPrice')}, stock {c.get('skuStock')}, "
                       f"{c.get('color')}/{c.get('size')})")
        out.append("\n> " + (a["text"] or "").replace("\n", "\n> ") + "\n")
    return "\n".join(out)


def _group(xs: list, by) -> dict:
    out = defaultdict(list)
    for x in xs:
        out[by(x)].append(x)
    return out


def metrics(rows: list[dict], labels: dict) -> dict:
    lat = defaultdict(list)
    for a in rows:
        if a["error"]:
            continue
        route = ("conversational" if not a["tools"] else "fallback" if a["verification"] == "fallback"
                 else a["tools"][-1]["mode"] or a["tools"][-1]["name"])
        for k, v in a["timing"].items():
            if v is not None:
                lat[(k, "all")].append(v)
                lat[(k, f"level:{a['level']}")].append(v)
                lat[(k, f"route:{route}")].append(v)
    latency = defaultdict(dict)
    for (k, grp), vals in lat.items():
        latency[grp][k] = {"n": len(vals), "p50": pct(vals, 50), "p95": pct(vals, 95)}
    lab = [labels[a["key"]] | {"auto": a} for a in rows if a["key"] in labels]
    tech = {k: v for k, v in labels.items() if k.startswith("techerr:")}
    n = len(lab) + len(tech)

    def rate(c: int, d: int) -> dict:
        return {"n": c, "of": d, "pct": round(100 * c / d, 1) if d else None}

    allv = [x for x in lab] + [v | {"auto": None} for v in tech.values()]
    outcome = {grp: dict(Counter(x["outcome"] for x in xs)) for grp, xs in _group(allv, lambda x: x["auto"]["level"] if x["auto"] else "L3").items()}
    outcome["all"] = dict(Counter(x["outcome"] for x in allv))
    errors = {e: rate(sum(e in x["errors"] for x in allv), n) for e in sorted({e for x in allv for e in x["errors"]})}
    stages = {s: rate(sum(x["stage"] == s and x["outcome"] in ("fail", "partial") for x in allv), n)
              for s in sorted({x["stage"] for x in allv if x["stage"]})}
    intents = dict(Counter(x["intent"] for x in allv))
    verified = [x for x in lab if x["auto"]["verification"] in ("verified", "repaired")]
    vwrong = [x["auto"]["key"] for x in verified if x["outcome"] in ("fail", "partial") and set(x["errors"]) - {"technical"}]
    fb = [x for x in lab if x["auto"]["verification"] == "fallback"]
    search_turns = [x for x in lab if x["auto"]["tools"]]
    # run-to-run variance: scenarios with >1 repeat of the same turn
    reps = defaultdict(list)
    for x in lab:
        a = x["auto"]
        if a["phase"] == "main":
            reps[(a["scenario"], a["turn"])].append(x)
    variance = {}
    for (sc, t), xs in reps.items():
        if len(xs) > 1:
            variance[f"{sc}:t{t}"] = {
                "reps": len(xs), "routes": sorted({x["auto"]["verification"] or "-" for x in xs}),
                "outcomes": [x["outcome"] for x in xs],
                "toolArgsDistinct": len({json.dumps([(t_["name"], t_["args"]) for t_ in x["auto"]["tools"]], sort_keys=True,
                                                    ensure_ascii=False) for x in xs}),
                "cardSetsDistinct": len({tuple(sorted(c["slug"] for c in x["auto"]["cards"])) for x in xs})}
    conv = [x for x in lab if x["auto"]["group"] == "supplement" or x["auto"]["level"] == "SAFETY"]
    conv_no_search = [x for x in conv if x["auto"]["replyKind"] in ("respond", "unsupported", "clarify")]
    return {"turns": len(rows), "labelled": len(lab), "technicalErrorTurns": len(tech),
            "quality": {"outcomeByLevel": outcome, "intent": intents, "errorTaxonomy": errors, "failingStage": stages,
                        "verifiedOrRepaired": len(verified), "verifiedButWrong": rate(len(vwrong), len(verified)),
                        "verifiedButWrongKeys": vwrong,
                        "fallback": {"rate": rate(len(fb), len(search_turns)),
                                     "quality": dict(Counter(x["fallbackQuality"] for x in fb)),
                                     "reasons": dict(Counter(x["auto"]["fallbackReason"] for x in fb))},
                        "repeatVariance": variance,
                        "conversational": {"turns": len(conv_no_search),
                                           "toolCalls": sum(len(x["auto"]["tools"]) for x in conv_no_search),
                                           "criticCalls": sum(x["auto"]["criticCalled"] for x in conv_no_search),
                                           "verificationBypassed": [x["auto"]["key"] for x in conv_no_search if x["auto"]["cards"]
                                                                    or x["auto"]["moneyNotOnCards"]]}},
            "latency": latency,
            "cost": {"totalUsd": round(sum(a["costUsd"] or 0 for a in rows), 4),
                     "perTurnP50": pct([a["costUsd"] or 0 for a in rows], 50, 4), "perTurnP95": pct([a["costUsd"] or 0 for a in rows], 95, 4),
                     "byPhaseUsd": {ph: round(sum(a["costUsd"] or 0 for a in xs), 4)
                                    for ph, xs in _group(rows, lambda a: a["phase"]).items()},
                     "modelCallsByRoute": {r: {"turns": len(xs), "callsPerTurn": round(sum(a["modelCalls"] for a in xs) / len(xs), 2),
                                               "usdPerTurnP50": pct([a["costUsd"] or 0 for a in xs], 50, 4),
                                               "usdPerTurnP95": pct([a["costUsd"] or 0 for a in xs], 95, 4)}
                                           for r, xs in _group(rows, lambda a: "conversational" if not a["tools"] else
                                                               "fallback" if a["verification"] == "fallback" else "search").items()},
                     "modelCallsPerTurn": round(sum(a["modelCalls"] for a in rows) / max(len(rows), 1), 2),
                     "tokensPerTurn": {k: round(sum(a["tokens"][k] for a in rows) / max(len(rows), 1)) for k in ("prompt", "output", "cacheRead")}}}


def references(rows: list[dict], products: dict[str, dict]) -> None:
    """Pre-registered ordinal references: the referred product is the one shown at that position in the earlier turn."""
    by = {(a["phase"], a["scenario"], a["rep"], a["turn"]): a for a in rows}
    for a in rows:
        ref = REFERENCES.get((a["scenario"], a["turn"]))
        if not ref:
            continue
        shown = by.get((a["phase"], a["scenario"], a["rep"], ref[0]))
        if not shown or len(shown["cards"]) < ref[1]:
            a["reference"] = {"expected": None, "ok": None, "note": "the earlier turn did not show that position"}
            continue
        slug = shown["cards"][ref[1] - 1]["slug"]
        name = (products.get(slug) or {}).get("nameHe") or ""
        ok = any(c["slug"] == slug for c in a["cards"]) or (bool(name) and name in a["text"])
        a["reference"] = {"expected": slug, "ok": ok}
        if not ok:
            a["autoFlags"].append("reference_not_resolved")


def main() -> None:
    live = Path(sys.argv[1])
    # --out <dir>: write the scoring elsewhere (always used for a frozen baseline: its committed files are never rewritten)
    dest = Path(sys.argv[sys.argv.index("--out") + 1]) if "--out" in sys.argv else live
    if dest.resolve() == live.resolve() and "baseline-g5" in live.resolve().as_posix():
        raise SystemExit("refusing to rewrite a frozen baseline: pass --out <dir>")
    dest.mkdir(parents=True, exist_ok=True)
    pkg = Package.load() if hasattr(Package, "load") else Package()
    products = {p["slug"]: p for p in pkg.catalog["products"]}
    recs = load(live)
    rows = [auto(r, products) | {"phase": r["phase"]} for r in recs]
    references(rows, products)
    (dest / "auto.json").write_text(json.dumps(rows, ensure_ascii=False, indent=1), encoding="utf-8")
    (dest / "review.md").write_text(review(rows), encoding="utf-8")
    print(json.dumps(Counter(f for a in rows for f in a["autoFlags"])), len(rows))
    if "--metrics" in sys.argv:
        labels = json.loads(((dest / "labels.json") if (dest / "labels.json").exists() else (live / "labels.json")).read_text(encoding="utf-8"))["turns"]
        (dest / "metrics.json").write_text(json.dumps(metrics(rows, labels), ensure_ascii=False, indent=1, default=str),
                                           encoding="utf-8")


if __name__ == "__main__":
    main()
