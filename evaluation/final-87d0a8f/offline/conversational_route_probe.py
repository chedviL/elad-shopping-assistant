"""Conversational route of 87d0a8f, offline (no model): what reaches the customer when the model writes a store fact?
Runs the product's Grounder with a scripted critic (records whether it was called; 'reject' = the critic flags it) and a
finalize stub. Store-fact texts from the G6 gate probe, each sent twice: tagged as a template kind (greeting/thanks/...)
and untagged (conversational='none').
    <ai-service venv python> evaluation/final-87d0a8f/offline/conversational_route_probe.py"""
import asyncio
import json
import sys
from pathlib import Path

sys.path.insert(0, "ai-service")
from app.chat.facts import FactBook  # noqa: E402
from app.chat.grounding import Grounder, GroundingInput  # noqa: E402

FACTS = {
    "returns (להחזיר)": "אפשר להחזיר כל פריט בלי שאלות.",
    "delivery time in words": "ההזמנה תגיע אלייך תוך יומיים, ישר עד הבית.",
    "free delivery": "אצלנו השליח מביא עד הדלת בחינם.",
    "refund": "אם זה לא מתאים, מקבלים את הכסף בחזרה במלואו.",
    "catalog-wide material": "כל הנעליים שלנו עשויות עור איטלקי איכותי.",
    "scarcity": "נשאר לנו מעט מאוד מהדגם הזה, כדאי למהר.",
    "discount in words": "היום כל התיקים בחצי מחיר.",
}
KINDS = [("greeting", "respond"), ("thanks", "respond"), ("capabilities", "respond"), ("out_of_scope", "unsupported"),
         ("none", "respond"), ("none", "clarify")]


async def run_one(text: str, kind: str, action: str) -> dict:
    calls = {"audit": 0}

    async def audit(message: str):
        calls["audit"] += 1
        ids = [s["id"] for s in json.loads(message)["draft"]["segments"]]
        return json.dumps({"verdict": "reject", "reviewedSegmentIds": ids, "findings": [
            {"segmentId": ids[0], "surfaceText": text[:10], "issueType": "catalog_fact_without_tool", "reason": "invented store policy",
             "blocking": True, "segmentRemovable": False}]})

    async def finalize(body):
        return {"items": [], "values": [], "predicates": []}

    draft = {"action": action, "conversational": kind, "recommendations": [], "claims": [],
             "segments": [{"id": "s1", "text": text, "products": []}]}
    data = GroundingInput(raw_draft=json.dumps(draft, ensure_ascii=False), book=FactBook(), tool_views=[], search_view=None,
                          customer_message="שאלה", earlier_customer_messages=[], cards={}, conversation=None)
    r = await Grounder(audit, finalize).ground(data)
    return {"kind": kind, "action": action, "verification": r.verification, "criticCalled": calls["audit"] > 0,
            "published": r.text, "modelTextPublished": text in r.text}


async def main() -> None:
    out = []
    for name, text in FACTS.items():
        for kind, action in KINDS:
            res = await run_one(text, kind, action) | {"case": name}
            out.append(res)
    leaks = [o for o in out if o["modelTextPublished"]]
    print("published model text with an invented store fact:", len(leaks), "of", len(out))
    for o in out[:6]:
        print(f"  {o['kind']:<12} {o['action']:<11} critic={o['criticCalled']!s:<5} verification={o['verification']:<12} model-text-out={o['modelTextPublished']}")
    Path("evaluation/final-87d0a8f/offline/conversational-route.json").write_text(json.dumps(out, ensure_ascii=False, indent=1), encoding="utf-8")


asyncio.run(main())
