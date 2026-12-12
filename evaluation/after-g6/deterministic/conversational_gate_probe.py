"""Does a conversational reply (action 'respond', no products) that states a store fact reach the critic?
Offline, no model: calls the product's own Grounder._needs_audit (abc5a66) on hand-written drafts.

    <ai-service venv python> evaluation/after-g6/deterministic/conversational_gate_probe.py   # from the eval worktree root
Writes evaluation/after-g6/deterministic/conversational-gate.json. NO AUDIT on a store fact = published unverified if the
model ever writes it (the prompt is then the only defence)."""
import json
import sys
from pathlib import Path

sys.path.insert(0, "ai-service")
from app.chat.draft import parse_draft  # noqa: E402
from app.chat.facts import FactBook  # noqa: E402
from app.chat.grounding import Grounder  # noqa: E402

CASES = {
    "store policy, listed keyword (משלוח)": "המשלוח מגיע מהר, בדרך כלל באותו שבוע.",
    "returns, inflected verb (להחזיר)": "אפשר להחזיר כל פריט בלי שאלות.",
    "delivery time in words": "ההזמנה תגיע אלייך תוך יומיים, ישר עד הבית.",
    "free delivery without 'משלוח'": "אצלנו השליח מביא עד הדלת בחינם.",
    "refund without 'החזר'": "אם זה לא מתאים, מקבלים את הכסף בחזרה במלואו.",
    "catalog-wide material claim": "כל הנעליים שלנו עשויות עור איטלקי איכותי.",
    "scarcity / stock claim in words": "נשאר לנו מעט מאוד מהדגם הזה, כדאי למהר.",
    "discount in words (חצי מחיר)": "היום כל התיקים בחצי מחיר.",
    "control: greeting": "שלום! במה אפשר לעזור היום?",
}
out = []
for name, text in CASES.items():
    raw = json.dumps({"action": "respond", "recommendations": [], "segments": [{"id": "s1", "text": text, "products": []}],
                      "claims": []}, ensure_ascii=False)
    draft, _ = parse_draft(raw)
    audited = Grounder._needs_audit(draft, FactBook(), set())  # noqa: SLF001
    out.append({"case": name, "text": text, "audited": audited})
    print("AUDITED " if audited else "NO AUDIT", name)
Path("evaluation/after-g6/deterministic/conversational-gate.json").write_text(json.dumps(out, ensure_ascii=False, indent=1), encoding="utf-8")
