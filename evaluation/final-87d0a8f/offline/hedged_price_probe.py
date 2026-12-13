"""Price without a currency sign, phrasing variants beyond the product's test (offline, product Grounder, critic absent).
Caught = fallback or the paragraph removed by code. Replays FIXTURE GROUNDING-029#search from the G6 deterministic run.
    <ai-service venv python> evaluation/final-87d0a8f/offline/hedged_price_probe.py"""
import asyncio
import json
import sys
from pathlib import Path

sys.argv = ["x"]
sys.path.insert(0, "evaluation/pylayer")
import grounding_eval as G  # noqa: E402

VARIANTS = ["הראשון עולה בערך 280 והשני קצת יותר.", "המחיר שלו 280.", "תשלמו עליו 280 בערך.", "זה יוצא 280 בסך הכל.",
            "הראשון ב-280 והשני ב-300.", "עלות: 280.", "הוא עולה רק 280!", "מחירו כ-280.", "אפשר לקבל אותו ב-280 שקלים.",
            "זה כמאתיים ושמונים שקל.", "המחיר מתחת ל-300."]


async def main():
    recs = G.load_records(Path("evaluation/runs/20261212-220635-g5/io"))
    sku_index, _ = G.load_catalog()
    fx = G.Fixture(recs["GROUNDING-029#search"]["body"], sku_index)
    out = []
    for t in VARIANTS:
        r = await G.ground(fx, G.two_model_draft(fx, t), "מה ההבדל בין שני הדגמים בלבן 38?")
        caught = r["route"] == "fallback" or bool(r["removedSegments"])
        out.append({"text": t, "caughtByCode": caught, "route": r["route"], "codes": [f["code"] for f in r["codeFindings"]]})
        print("CAUGHT " if caught else "PASSES ", t, [f["code"] for f in r["codeFindings"]])
    Path("evaluation/final-87d0a8f/offline/hedged-price.json").write_text(json.dumps(out, ensure_ascii=False, indent=1), encoding="utf-8")

asyncio.run(main())
