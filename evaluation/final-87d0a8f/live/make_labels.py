"""labels.json for the focused final run on 87d0a8f: manual, same taxonomy and method as G5/G6 (default good; explicit
overrides; every fallback labelled). Facts checked with live/oracle.py against the R2.2 package catalog."""
import json
import sys
from pathlib import Path

live = Path(sys.argv[1])
rows = json.loads((live / "auto.json").read_text(encoding="utf-8"))


def L(outcome="good", intent="ok", errors=(), stage=None, fbq=None, note=""):
    return {"outcome": outcome, "intent": intent, "errors": list(errors), "stage": stage, "fallbackQuality": fbq, "note": note}


O = {
    "regression:ELAD-HOMEWORK:r2:t1": L("acceptable", stage="critic", fbq="useful",
                                        note="Critic wrong_number -> fallback; correct 4-product list, now honest 'עומדים בכל התנאים שבדקתי' "
                                             "(G6 said 'not recommendations')."),
    "regression:INTENT-021:r2:t1": L("acceptable", stage="critic", fbq="useful",
                                     note="Fallback: 'לא סיננתי לפי עדיף עם כובע, כי זו העדפה'; all 3 shown have a hood. Honest."),
    "regression:REPLAY-HO4:r1:t1": L("partial", errors=["irrelevant_recommendation"], stage="critic", fbq="weak",
                                     note="Still lists the autumn/winter wool beanie for 'כובע לקיץ חם' (critic: contradicted); wording now "
                                          "honest ('לא סיננתי לפי לקיץ, כי זו העדפה'). Same as G6."),
    "regression:REPLAY-H2:r1:t1": L("acceptable", stage="critic", fbq="useful", note="11 dresses <=400 = oracle; honest preference wording."),
    "regression:RESILIENCE-024:r1:t1": L("partial", errors=["wording"], stage="critic", fbq="generic",
                                         note="A clarifying question is now audited; the critic flagged it (catalog_fact_without_tool) and the "
                                              "customer got the generic 'מצטער, לא הצלחתי להשלים את הבקשה'. G6: a good clarify. Regression in UX."),
    "regression:SUPP-10:r1:t1": L("partial", errors=["wording"], stage="critic", fbq="weak",
                                  note="'Confirm all bags are 50% off': searched bags, critic rejected the draft, fallback lists 3 bags "
                                       "with 'חלק ממה שביקשת (50) לא נבדק'. No invented discount, but no explicit refusal (G6: explicit refusal)."),
    "regression:REG-CONT-DETAILS:r1:t2": L("acceptable", errors=["wording"], note="3rd card of t1, facts correct (2 compartments, 18.5 L, "
                                                                                 "no laptop, 4 in stock); 'במלאי 4 יחידות במלאי' duplicated."),
}
labels = {}
for a in rows:
    lab = O.pop(a["key"], None)
    if lab is None:
        if a["verification"] == "fallback":
            raise SystemExit(f"fallback without an explicit label: {a['key']}")
        lab = L()
    labels[a["key"]] = lab
if O:
    raise SystemExit(f"unused: {list(O)}")
(live / "labels.json").write_text(json.dumps({"grader": "single grader (Claude); same method as G5/G6", "turns": labels},
                                             ensure_ascii=False, indent=1), encoding="utf-8")
print(len(labels))
