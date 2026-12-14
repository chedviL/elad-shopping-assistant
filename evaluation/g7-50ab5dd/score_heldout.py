"""Scores the held-out acceptance turns against the suite's expected result sets (LOCAL ONLY, git-ignored inputs).
    uv run python g7-50ab5dd/score_heldout.py heldout-local/live-p2      # from evaluation/: writes heldout-local/live-p2/heldout-score.json
Per turn: cards must be products of the expected set; an expected empty set must be an honest no-match without cards; a
non-empty set must not be answered 'no match'; a stated product count must equal the expected count; descending price
order is checked when the request asks for it. The structured arguments the model sent are recorded so a miss can be
attributed (missing sale / quantity condition, wrong category, wrong operator). Only ids and verdicts leave this folder.
"""
import json
import re
import sys
from collections import Counter
from decimal import Decimal
from pathlib import Path

NUM = re.compile(r"(\d+)\s*(?:מוצרים|פריטים|דגמים|תוצאות|אפשרויות|זוגות|תיקים|חגורות|ארנקים|כובעים|שמלות|חולצות)")
WORDS = {"אחד": 1, "אחת": 1, "שני": 2, "שתי": 2, "שניים": 2, "שתיים": 2, "שלושה": 3, "שלוש": 3, "ארבעה": 4, "ארבע": 4,
         "חמישה": 5, "חמש": 5, "שישה": 6, "שש": 6, "שבעה": 7, "שבע": 7, "שמונה": 8}


def main() -> None:
    d = Path(sys.argv[1])
    cases = {c["id"]: c for c in json.loads(Path("heldout-local/heldout-cases.json").read_text(encoding="utf-8"))}
    exp = json.loads(Path("heldout-local/heldout-expected.json").read_text(encoding="utf-8"))
    rows = json.loads((d / "auto.json").read_text(encoding="utf-8"))
    out = []
    for a in rows:
        cid = a["scenario"]
        case, e = cases[cid], exp[cid]
        q = case["query"]
        conds = {t[0] for b in q["branches"] for t in b}
        want = set(e["products"])
        cards = [c["slug"] for c in a["cards"]]
        wrong = [s for s in cards if s not in want]
        text = a["text"] or ""
        stated = [int(m.group(1)) for m in NUM.finditer(text)]
        args = json.dumps([t["args"] for t in a["tools"]], ensure_ascii=False)
        sent_sale = '"on_sale"' in args or "sale" in args
        sent_stock = "quantity" in args or "stock" in args
        verdict, why = "correct", []
        if e["productCount"] == 0:
            if cards:
                verdict, why = "wrong", ["false match: cards shown for an empty expected set"]
            elif a["resultStatus"] not in ("no_matches",) and a["verification"] != "fallback":
                why.append(f"empty set answered with resultStatus={a['resultStatus']}")
        else:
            if not cards and a["resultStatus"] == "no_matches":
                verdict, why = "wrong", ["false no-match"]
            elif not cards:
                verdict, why = "partial", ["no cards shown"]
            if wrong:
                verdict = "wrong"
                why.append(f"{len(wrong)}/{len(cards)} cards outside the expected set")
        if stated and e["productCount"] not in stated:
            why.append(f"stated count {stated} != expected {e['productCount']}")
            if verdict == "correct":
                verdict = "partial"
        if q.get("sort") == "desc" and len(a["cards"]) > 1:
            prices = [Decimal(c["cardPrice"]) for c in a["cards"] if c.get("cardPrice")]
            if prices != sorted(prices, reverse=True):
                why.append("cards not in descending price order")
                if verdict == "correct":
                    verdict = "partial"
        cap = "sale" if "sale" in conds else "stock" if "stock" in conds else None
        if cap == "sale" and not sent_sale:
            why.append("sale condition not sent (no sale filter in the tool contract)")
        if cap == "stock" and not sent_stock:
            why.append("quantity condition not sent")
        out.append({"id": cid, "kind": cap or next(iter(sorted(conds - {"category"})), "category"), "expectedCount": e["productCount"],
                    "verdict": verdict, "why": why, "verification": a["verification"], "resultStatus": a["resultStatus"],
                    "cards": len(cards), "wrongCards": len(wrong), "costUsd": a["costUsd"], "turnMs": a["timing"]["turnMs"]})
    summary = {"turns": len(out), "verdicts": dict(Counter(o["verdict"] for o in out)),
               "byKind": {k: dict(Counter(o["verdict"] for o in out if o["kind"] == k)) for k in sorted({o["kind"] for o in out})},
               "falseNoMatch": [o["id"] for o in out if "false no-match" in o["why"]],
               "falseMatch": [o["id"] for o in out if any("false match" in w for w in o["why"])],
               "cardsOutsideSet": sum(o["wrongCards"] for o in out), "fallback": sum(o["verification"] == "fallback" for o in out)}
    (d / "heldout-score.json").write_text(json.dumps({"summary": summary, "turns": out}, ensure_ascii=False, indent=1), encoding="utf-8")
    print(json.dumps(summary, ensure_ascii=False, indent=1))


if __name__ == "__main__":
    main()
