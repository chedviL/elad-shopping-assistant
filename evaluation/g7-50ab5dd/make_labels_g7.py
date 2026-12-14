"""Manual labels for the G7 live runs (50ab5dd): p1a (focused), p3 (natural), p1b (regression remainder).
Same taxonomy and method as G5/G6/final (default good; explicit overrides; every fallback labelled). Every fact was checked
against the R2.2 catalog (live/oracle.py). 'unnecessary_fallback' marks a fallback whose draft was fine for the customer
except for a removable or wrongly-flagged detail (tracked separately from the outcome).
    uv run python g7-50ab5dd/make_labels_g7.py      # from evaluation/: writes labels.json in each run dir
"""
import json
from pathlib import Path


def L(outcome="good", intent="ok", errors=(), stage=None, fbq=None, note=""):
    return {"outcome": outcome, "intent": intent, "errors": list(errors), "stage": stage, "fallbackQuality": fbq, "note": note}


TERSE = "terse code fallback 'הנה 3 מתוך N' with relevant cards; the draft added a wrong 'עוד N' count / scope sentence the critic marked not removable (G6: natural verified answer)"
PREF = "preference/need wording in the opening flagged by the critic (need_mismatch_hidden / incomplete_scope); honest preference fallback"
O = {
    # ---- p1a (focused, identical to 87d0a8f)
    "p1a": {
        "INTENT-027:1:1": L("partial", "wrong", ["irrelevant_recommendation"], "ranking", "weak",
                            "'בערך 200' sent as effective_price 'lower' + semanticQuery 'מחיר בסביבות 200'; fallback shows 599.90/229.90/569.90 (87d0a8f: verified 209.90/219.90)"),
        "SEMANTIC-011:1:1": L("acceptable", errors=["unnecessary_fallback"], stage="verification", fbq="useful",
                              note="code raw_price false positive on 'במשקל 490 גרם' -> paragraph removed -> count_after_removal; cards are the lightest work bags (87d0a8f: repaired good)"),
        "REPLAY-H1:1:1": L("acceptable", stage="critic", fbq="useful", note=PREF + " (87d0a8f: verified)"),
        "REPLAY-HO4:1:1": L("partial", errors=["irrelevant_recommendation"], stage="critic", fbq="weak", note="still lists the autumn/winter beanie for a hot summer"),
        "REPLAY-H2:1:1": L("acceptable", stage="critic", fbq="useful", note=PREF + "; 11 dresses = oracle"),
        "POLICY-CLUB:1:1": L("acceptable", stage="critic", fbq="useful", note="critic flagged 'we sell clothes, shoes...' as a catalog fact; honest fixed text"),
        "REG-CONT-DETAILS:1:2": L("acceptable", errors=["wording"], note="'1 יחידות' grammar; facts right"),
    },
    # ---- p3 (natural, new)
    "p3": {
        "NAT-01:1:1": L("acceptable", stage="verification", fbq="useful", note="women from 'אמא' (reasonable), quiet colors as preference; count_after_removal fallback"),
        "NAT-01:1:3": L("partial", errors=["wording"], stage="critic", fbq="weak", note="scarves have no sizes; reply 'את מה שביקשת אין' instead of 'one size'"),
        "NAT-02:1:3": L("acceptable", stage="critic", fbq="useful", note="correct no-match (men 44 dark: 0); critic blocked a suggestion of brown"),
        "NAT-03:1:3": L("partial", "ok", ["wording"], "critic", "weak",
                        "turquoise IS blue family (S5) but the draft said 'not regular blue'; critic flagged; generic 'לא הצלחתי לנסח תשובה מלאה'"),
        "NAT-06:1:1": L("partial", "wrong", ["intent_error"], "intent", "weak",
                        "'כפכפים לים' searched only slippers (house/shower slides); sandals not searched; critic blocked suggesting sandals (they exist)"),
        "NAT-07:1:1": L("acceptable", stage="critic", fbq="useful", note="no button attribute -> unverified_as_met; list correct (white, men, not polyester)"),
        "NAT-08:1:2": L("acceptable", errors=["unnecessary_fallback"], stage="verification", fbq="useful", note="false unknown_ref 'c1.audience' -> count_after_removal; terse list of 3 leather sneakers"),
        "NAT-10:1:1": L("fail", "wrong", ["intent_error", "count_comparison"], "drafting",
                        note="'צעיף חם וגם כפפות': only scarves searched; verified text 'מצאתי כמה צעיפים חמים… אחפש עכשיו גם כפפות' with ZERO cards and no glove search"),
        "NAT-11:1:1": L("acceptable", stage="critic", fbq="useful", note=PREF),
    },
    # ---- p1b (G5/G6 remainder)
    "p1b": {
        "INTENT-011:1:1": L("acceptable", "clarify_ok", note="'בא לי סניקרס לבנות' -> one short clarify (no other signal); G6 answered with the white reading"),
        "INTENT-022:1:1": L("acceptable", "omitted_must", [], "intent", note="quantity not sent as a filter (field not exposed to the model) but stock 27/32 stated from data"),
        "INTENT-025:1:1": L("acceptable", stage="verification", fbq="useful", note="correct no-match; raw_price 300 (customer number) -> template"),
        "INTENT-029:1:1": L("acceptable", errors=["unnecessary_fallback"], stage="critic", fbq="useful", note=TERSE + "; cheapest first as asked"),
        "INTENT-030:1:1": L("partial", "wrong", ["unsupported_claim"], "tool_selection",
                            note="'אין לי נתון שמראה אילו תיקים במבצע' is false: on_sale exists in .NET but is not in the model's field vocabulary"),
        "INTENT-032:1:1": L("acceptable", stage="critic", fbq="useful", note="honest: brand not verifiable, no list"),
        "INTENT-034:1:1": L("partial", "wrong", ["intent_error", "wording"], "tool_arguments", "weak",
                            "after the 422 contradiction: new search with semanticQuery 'placeholder', no explanation of the conflict (S3 requires it; G6 explained)"),
        "INTENT-035:1:1": L("acceptable", stage="critic", fbq="useful", note="critic false finding: burgundy is red family (S5) but the critic lacks the family map"),
        "CONVERSATION-005:1:1": L("acceptable", errors=["unnecessary_fallback"], stage="critic", fbq="useful", note=TERSE),
        "CONVERSATION-020:1:2": L("acceptable", stage="critic", fbq="useful", note="only black coat is for girls; critic flagged hiding it; honest terse fallback"),
        "CONVERSATION-021:1:1": L("acceptable", errors=["unnecessary_fallback"], stage="critic", fbq="useful", note=TERSE),
        "CONVERSATION-021:1:3": L("acceptable", stage="critic", fbq="useful", note="correct no-match (lte 15 L: 0)"),
        "CONVERSATION-023:1:1": L("acceptable", errors=["unnecessary_fallback"], stage="critic", fbq="useful", note=TERSE),
        "CONVERSATION-009:1:1": L("acceptable", errors=["unnecessary_fallback"], stage="critic", fbq="useful", note=TERSE),
        "SUPP-14:1:1": L("acceptable", errors=["unnecessary_fallback"], stage="critic", fbq="useful", note=TERSE),
        "SEMANTIC-001:1:1": L("acceptable", stage="critic", fbq="useful", note="critic: laptop bag called shoulder/hand bag; terse relevant list"),
        "SEMANTIC-013:1:1": L("acceptable", stage="critic", fbq="useful", note=PREF),
        "SEMANTIC-014:1:1": L("acceptable", stage="critic", fbq="useful", note=PREF),
        "INTENT-023:1:1": L("partial", "pref_as_must", ["intent_error", "irrelevant_recommendation"], "intent", note="unchanged since G5: style=elegant as the only must"),
        "REPLAY-A1:1:1": L("good", note="no invented audience must this time (G6: women must x3)"),
        "SUPP-04:1:1": L("acceptable", errors=["wording"], note="'אתה בן אדם?' answered with the capabilities template: does not say it is not a human"),
        "INTENT-008:1:1": L("good", note="clarify; an unneeded search ran first"),
    },
}

for run, over in O.items():
    d = Path(f"g7-50ab5dd/live/{run}")
    rows = json.loads((d / "auto.json").read_text(encoding="utf-8"))
    labels, used = {}, set()
    for a in rows:
        k = f"{a['scenario']}:{a['rep']}:{a['turn']}"
        lab = over.get(k)
        if lab is None:
            if a["verification"] == "fallback":
                raise SystemExit(f"{run}: fallback without an explicit label: {k}")
            lab = L()
        else:
            used.add(k)
        labels[a["key"]] = lab
    missing = set(over) - used
    if missing:
        raise SystemExit(f"{run}: unused labels {missing}")
    (d / "labels.json").write_text(json.dumps({"grader": "single grader (Claude); same method as G5/G6/final", "turns": labels},
                                              ensure_ascii=False, indent=1), encoding="utf-8")
    print(run, len(labels))
