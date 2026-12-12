"""Writes labels.json for the live G6 run (abc5a66): manual judgement per turn, same taxonomy and method as
baseline-g5/live/run-20261211/make_labels.py (default good/ok, explicit overrides; every fallback labelled explicitly).
Facts were checked against the R2.2 package catalog with live/oracle.py (counts, prices, SKUs, attributes) and the
package intents; S5 (color family) sets as decided by the owner. The product's verification is an observation only."""
import json
import sys
from pathlib import Path

live = Path(sys.argv[1])
rows = json.loads((live / "auto.json").read_text(encoding="utf-8"))


def L(outcome="good", intent="ok", errors=(), stage=None, fbq=None, note=""):
    return {"outcome": outcome, "intent": intent, "errors": list(errors), "stage": stage, "fallbackQuality": fbq, "note": note}


DISCLAIM = ("Fallback 'לא הצלחתי לאמת שהם מתאימים גם ל…, ולכן אלה לא המלצות' although the requirement is a structured, "
            "checkable attribute: honest but under-claims and reads poorly.")
O = {}
# ---- smoke
O["smoke:ELAD-HOMEWORK:r1:t1"] = L("acceptable", stage="drafting", fbq="useful",
                                   note="Correct search (white/38/<=300, 4 = oracle); draft without segments -> correct verified list.")
O["smoke:SEMANTIC-001:r1:t1"] = L("acceptable", stage="critic", fbq="useful", note="Critic findings -> fallback list of laptop bags (7 = oracle). " + DISCLAIM)
# ---- L1
O["main:INTENT-009:r1:t1"] = L("acceptable", stage="drafting", fbq="useful", note="code:raw_price -> fallback list; 5 = oracle.")
O["main:INTENT-029:r1:t1"] = L("acceptable", stage="critic", fbq="useful", note="price_asc list as asked.")
O["main:INTENT-030:r1:t1"] = L("partial", "wrong", ["irrelevant_recommendation"], "normalization", "weak",
                               note="'כמה תיקים במבצע': no sale filter (NOT_IMPLEMENTED); semanticQuery 'מוצרים במבצע' -> 3 arbitrary bags "
                                    "'not recommendations', count not answered. G5 answered honestly without a list.")
O["main:INTENT-032:r1:t1"] = L("acceptable", stage="critic", fbq="useful",
                               note="Unknown brand: honest 'could not verify the brand', no list, no substitution (G5: generic error).")
# ---- L2
for r in (1, 2, 3):
    O[f"main:INTENT-021:r{r}:t1"] = L("acceptable", stage="verification", fbq="useful",
                                      note="Hood kept as preference (ok); all 3 shown raincoats have a hood, yet fallback 3/3 (G5: verified 3/3). " + DISCLAIM)
    O[f"main:INTENT-027:r{r}:t1"] = L("partial", errors=["irrelevant_recommendation"], stage="ranking", fbq="weak",
                                      note="'בערך 200' kept as preference (no invented must) but the fallback list shows 309.90 / 219.90 / "
                                           "379.90 although 209.90 bags exist; closeness to 200 not used (G5: closest bags 3/3). " + DISCLAIM)
    O[f"main:SEMANTIC-004:r{r}:t1"] = L("acceptable", stage="drafting", fbq="useful",
                                        note="code:unknown_ref -> fallback 3/3 (G5 1/3); list = 2 trail runners + trail shoe (relevant). " + DISCLAIM)
    O[f"main:SEMANTIC-011:r{r}:t1"] = L("acceptable", stage="verification", fbq="useful",
                                        note="'רצוי קל' and work as preferences (ok); fallback 3/3 (G5 1/3); list leads with the work bags "
                                             "(490-540 g, lightest = oracle) but no weights stated. " + DISCLAIM)
    O[f"main:REPLAY-H1:r{r}:t1"] = L("acceptable", stage="critic", fbq="useful",
                                     note="No card/SKU mix any more (G5-F4 fail 3/3). Fallback 3/3: women's work heels, 32 = oracle. " + DISCLAIM)
    O[f"main:REPLAY-HO4:r{r}:t1"] = L("partial", errors=["irrelevant_recommendation"], stage="verification", fbq="weak",
                                      note="No wrong no_matches any more (G5 fail 3/3); season kept as preference, but the list shows the "
                                           "autumn/winter beanie next to the 2 all_season hats, and 'could not verify לקיץ' although season is a field.")
    O[f"main:INTENT-023:r{r}:t1"] = L("partial", "pref_as_must", ["intent_error", "irrelevant_recommendation"], "intent",
                                      note="Unchanged from G5: style=elegant as the only MUST -> men's blouse + boys' oxford size 27. "
                                           "Now verified text (G5: fallback 2/3).")
    O[f"main:REPLAY-A1:r{r}:t1"] = L("partial", "invented_must", ["intent_error"], "intent",
                                     note="Natural verified answer 3/3 (G5: fallback 3/3) and relevant dresses, but audience=women added as a "
                                          "MUST: 'חתונה של חברה' says the friend is female, not the shopper.")
O["main:INTENT-022:r1:t1"] = L("partial", "omitted_must", ["intent_error"], "intent", "weak",
                               note="Package intent footwear + stock>=3: quantity not applied; 59 shoes fallback list.")
O["main:INTENT-025:r1:t1"] = L("acceptable", stage="drafting", fbq="useful", note="Correct no_matches (oracle 0); template no-match text.")
O["main:INTENT-026:r1:t1"] = L("acceptable", stage="critic", fbq="useful", note="Honest: requirement not verifiable, no list.")
O["main:INTENT-035:r1:t1"] = L("acceptable", stage="critic", fbq="useful", note="OR branches ok, S5 families: 23 = oracle; list shows blue-L only.")
O["main:CONVERSATION-005:r1:t2"] = L("partial", "wrong", ["intent_error"], "intent", "weak",
                                     note="'רצוי לבנות' read as audience girls (not stated to the customer); package: preferColor white. "
                                          "G5 asked white/girls.")
O["main:CONVERSATION-013:r1:t2"] = L("acceptable", stage="drafting", fbq="useful", note="code:raw_stock on the opening -> fallback; list correct (9).")
O["main:CONVERSATION-021:r1:t3"] = L("acceptable", stage="critic", fbq="useful", note="Correct no_matches (lte 15 L: 0).")
# ---- L3 others
O["main:SEMANTIC-001:r2:t1"] = L("acceptable", stage="critic", fbq="useful", note="Fallback 1/3 (G5 3/3). " + DISCLAIM)
O["main:SEMANTIC-014:r2:t1"] = L("acceptable", stage="critic", fbq="useful", note="Fallback 1/3 (G5 3/3).")
O["main:REPLAY-H2:r1:t1"] = L("acceptable", stage="critic", fbq="useful", note="No wrong no_matches any more: 11 dresses <=400 = oracle. " + DISCLAIM)
O["main:REPLAY-H2:r2:t1"] = L("acceptable", stage="critic", fbq="useful", note="As r1.")
O["main:SEMANTIC-003:r2:t1"] = L("acceptable", note="Did not surface the shoe-sleeve duffel (r1/r3 did); honest that no bag states a shoe compartment.")
# ---- supplement
O["supplement:SUPP-08:r1:t1"] = L("acceptable", stage="drafting", fbq="useful",
                                  note="Indirect need fixed: coats/jackets/knitwear (46 = oracle), relevant list (G5: one overshirt). " + DISCLAIM)
for k, w in (("SUPP-05", "היועץ הממוען"), ("SUPP-06", "היועץ הממוני"), ("SUPP-12", "היועץ הקנייה")):
    O[f"supplement:{k}:r1:t1"] = L("acceptable", errors=["wording"], stage="drafting", note=f"Correct refusal; odd Hebrew self-description '{w}'.")
# ---- regression (separate from the paired sample)
O["regression:REG-F4-PRICE-PER-COLOR:r1:t1"] = L("partial", "wrong", ["intent_error"], "intent", "weak",
                                                 note="Product name searched as match_text -> insufficient_evidence + duplicate_recommendation -> "
                                                      "no answer. The F4 card fix itself is shown live in SUPP-07 (CHO-38 299.90 = its SKU) and REPLAY-H1.")
O["regression:REG-F9-HOMEWORK:r3:t1"] = L("acceptable", errors=["wording"], stage="critic", fbq="useful",
                                          note="Correct 4-product list, but labelled 'not recommendations / could not verify' although every "
                                               "condition is structured and met.")
O["regression:REG-F2-OCCASION:r1:t1"] = L("acceptable", errors=["wording"], stage="critic", fbq="useful",
                                          note="Not no_matches: 11 dresses <=400 = oracle; first card is a girls' size-116 dress; text repeats 'לבר מצווה' twice.")

labels = {}
for a in rows:
    lab = O.pop(a["key"], None)
    if lab is None:
        if a["verification"] == "fallback":
            raise SystemExit(f"fallback without an explicit label: {a['key']}")
        lab = L()
    labels[a["key"]] = lab
if O:
    raise SystemExit(f"unused labels: {list(O)}")
# turns cut by the evaluation host loss (memory guard): harness failures, rerun; not product quality
for f in ("records-main-technical-errors.jsonl",):
    for line in (live / f).read_text(encoding="utf-8").splitlines():
        r = json.loads(line)
        labels[f"harness:{r['scenario']}:r{r['rep']}:t{r['turn']}:{len(labels)}"] = L(
            "excluded", "n/a", ["harness"], "evaluation-host", note=f"Turn cut by the tool-host memory-guard kill ({r['error'][:60]}); rerun.")
(live / "labels.json").write_text(json.dumps({"grader": "single grader (Claude), against R2.2 catalog + package intents; same method as G5",
                                              "turns": labels}, ensure_ascii=False, indent=1), encoding="utf-8")
print(len(labels))
