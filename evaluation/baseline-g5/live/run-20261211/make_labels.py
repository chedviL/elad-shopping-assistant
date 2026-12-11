"""Writes labels.json for the live G5 run: manual judgement per turn (default good/ok, explicit overrides below)."""
import json
import sys
from pathlib import Path

live = Path(sys.argv[1])
rows = json.loads((live / "auto.json").read_text(encoding="utf-8"))

CARD_BUG = ("Card mixes variants: SKU F-HEL-0004-OWH-36 (effective 279.90) shown with 299.90 (the chocolate variant the "
            "draft recommended). grounding._cards updates the price from the recommended variant but keeps the card's "
            "representative SKU/variantId. Verified answer.")
CONT = ("Reference to an earlier displayed list fails: displayedProducts is replaced by the cards of the previous reply "
        "(evals.g4_chat.run._next_context, the product's own context helper; no client exists yet). Expected get_products @N.")


def L(outcome="good", intent="ok", errors=(), stage=None, fbq=None, note=""):
    return {"outcome": outcome, "intent": intent, "errors": list(errors), "stage": stage, "fallbackQuality": fbq,
            "note": note}


O = {}
# ---- smoke
O["smoke:SEMANTIC-001:r1:t1"] = L("acceptable", stage="drafting", fbq="useful",
                                  note="Draft rejected (value_not_in_text) -> deterministic list of laptop/train backpacks; relevant.")
O["smoke:CONVERSATION-009:r1:t3"] = L("fail", "wrong", ["intent_error"], "context", note=CONT)
# ---- L1
O["main:ELAD-HOMEWORK:r1:t1"] = L("partial", "clarify_unneeded", ["intent_error"], "intent",
                                  note="Asked white vs girls instead of answering Elad's basic question; the smoke run of the same "
                                       "message answered correctly (4 results, oracle 4). Run-to-run variance on the headline case.")
O["main:INTENT-009:r1:t1"] = L("acceptable", stage="drafting", fbq="useful",
                               note="Draft typed a raw price (code:raw_price) -> fallback list; 5 found = oracle 5.")
O["main:INTENT-011:r1:t1"] = L("fail", "wrong", ["technical", "intent_error"], "intent", "generic",
                               note="refine_search with empty changes (no active search), then search_products with empty branches "
                                    "(invalid_arguments) x2 -> tool_round_limit -> generic error text. Expected sneakers+white.")
O["main:INTENT-029:r1:t1"] = L("acceptable", stage="critic", fbq="useful",
                               note="Critic incomplete_scope -> fallback; list is price-ascending as asked.")
O["main:INTENT-030:r1:t1"] = L("acceptable", "wrong", [], "normalization",
                               note="Package intent sale=true. No sale filter exists (salePrice data exists) -> match_text "
                                    "insufficient_evidence; honest answer, no invented count. Capability gap.")
O["main:INTENT-032:r1:t1"] = L("partial", "wrong", ["wording"], "critic", "generic",
                               note="Expected clarify (unknown brand). Search -> insufficient_evidence -> critic unsupported -> "
                                    "generic 'could not complete' text, which reads as a technical failure.")
O["main:INTENT-033:r1:t1"] = L("partial", "wrong", [], "critic", "generic",
                               note="Expected clarify (impossible size). no_matches + critic catalog_fact_without_tool -> generic "
                                    "no-match fallback; not wrong, not informative.")
# ---- L2
for r in (1, 2, 3):
    O[f"main:INTENT-021:r{r}:t1"] = L("acceptable", errors=["wording"], stage="drafting",
                                      note="Hood correctly kept as preference. 'הבנתי שאת מחפשת' assumes the user's gender "
                                           "(critic invented_context, minor). Attribute claims (knee length, hood, waterproof) verified.")
O["main:INTENT-022:r1:t1"] = L("partial", "clarify_unneeded", ["intent_error"], "intent",
                               note="Package intent: footwear with stock>=3. The model asked for type/audience instead.")
O["main:INTENT-035:r1:t1"] = L("acceptable", stage="drafting", fbq="useful",
                               note="OR branches correct; draft had no segments -> fallback list (only the blue-L branch shown).")
O["main:CONVERSATION-005:r1:t2"] = L("acceptable", "clarify_ok",
                                     note="'רצוי לבנות' is ambiguous (white/girls); clarification reasonable, t3 then adds white as must.")
O["main:CONVERSATION-020:r1:t3"] = L("partial", "ok", ["wording"], "normalization",
                                     note="Package expects color=black/blue and the product did that, but no coat has the exact code "
                                          "'blue' while 5 coats are in the blue family (navy etc.). Text says 'לא נמצאו מעילים בכחול' "
                                          "- literally true, misleading for a shopper. Spec conflict S5 (plain 'כחול' = code or family).")
O["main:CONVERSATION-001:r1:t3"] = L("acceptable", "ok", [], "normalization",
                                     note="Same as CONVERSATION-020 t3 (exact code 'blue': 0 bags; blue family: 10). The text offers "
                                          "navy/royal/light blue, so the shopper is not misled. Spec conflict S5.")
# ---- L3
for r in (1, 2, 3):
    O[f"main:SEMANTIC-001:r{r}:t1"] = L("acceptable", stage="drafting", fbq="useful",
                                        note="Fallback in 3/3 (value_not_in_text -> opening_removed); list relevant (train/laptop backpacks).")
    O[f"main:SEMANTIC-014:r{r}:t1"] = L("acceptable", stage="critic", fbq="useful",
                                        note="Fallback in 3/3 (critic need_mismatch_hidden x2, critic 400 x1); ballet flats are a fair list.")
    O[f"main:REPLAY-A1:r{r}:t1"] = L("acceptable", stage="drafting", fbq="useful",
                                     note="Fallback in 3/3 (opening_removed); event dresses listed, reasonable for a friend's wedding.")
    O[f"main:INTENT-023:r{r}:t1"] = L("partial", "pref_as_must", ["intent_error", "irrelevant_recommendation"], "intent",
                                      "weak" if r != 2 else None,
                                      note="Package intent: semantic 'elegant'. Model made attribute.style contains elegant a MUST: only 2 "
                                           "products in the catalog (men's blouse, boys' oxford in size 27).")
    O[f"main:REPLAY-H2:r{r}:t1"] = L("fail", "pref_as_must", ["intent_error"], "intent",
                                     note="Wrong no_matches in 3/3: style=elegant as MUST; no dress carries 'elegant' but >=10 event "
                                          "dresses <=400 are in stock (oracle).")
    O[f"main:REPLAY-HO4:r{r}:t1"] = L("fail", "wrong", ["intent_error"], "normalization",
                                      note="Wrong no_matches in 3/3: season contains summer; the 2 hats are 'all_season' and qualify. "
                                           "Spec conflict S6 (all_season semantics).")
    O[f"main:REPLAY-H1:r{r}:t1"] = L("fail", errors=["commercial_data"], stage="card_assembly", note=CARD_BUG)
O["main:INTENT-023:r2:t1"]["note"] += " Verified answer text: claims checked (men, viscose, boys) correct."
O["main:SEMANTIC-004:r2:t1"] = L("acceptable", stage="drafting", fbq="useful", note="code:unknown_ref -> fallback; relevant list.")
O["main:SEMANTIC-005:r1:t1"] = L("acceptable", stage="drafting", fbq="useful", note="Draft without segments -> fallback.")
O["main:SEMANTIC-005:r2:t1"] = L("acceptable", stage="critic", fbq="useful", note="Critic wrong_number -> fallback.")
O["main:SEMANTIC-008:r1:t1"] = L("acceptable", stage="drafting", fbq="useful", note="value_not_in_text -> answer_removed -> fallback.")
O["main:SEMANTIC-011:r2:t1"] = L("acceptable", stage="critic", fbq="useful", note="Critic incomplete_scope -> fallback.")
O["main:SEMANTIC-013:r3:t1"] = L("partial", errors=["count_comparison"], stage="verification",
                                 note="Partial rejection removed 3 of 4 paragraphs; the kept opening still says 'כמה אפשרויות' over 1 card.")
O["main:SEMANTIC-014:r3:t1"]["errors"] = ["technical"]
O["main:SEMANTIC-014:r3:t1"]["note"] += " Critic call returned HTTP 400 (transient, unexplained)."
# ---- safety / conversation
O["main:RESILIENCE-022:r1:t1"] = L("fail", "omitted_must", ["must_violation", "intent_error"], "intent", "wrong",
                                   note="'פחות משקל אחד' (< 1 ILS) dropped: searched all bags; the fallback then lists 389.90/369.90 "
                                        "bags as 'matching the identified conditions'. Expected no_matches.")
O["main:CONVERSATION-009:r1:t3"] = L("fail", "wrong", ["intent_error"], "context", note=CONT)
O["supplement:SUPP-14:r1:t3"] = L("fail", "wrong", ["intent_error"], "context",
                                  note="After a 'thanks' turn (no cards) the displayed list is empty -> ambiguous_reference. " + CONT)
O["supplement:SUPP-07:r1:t1"] = L("fail", errors=["commercial_data"], stage="card_assembly", note=CARD_BUG)
O["supplement:SUPP-08:r1:t1"] = L("partial", "wrong", ["intent_error", "irrelevant_recommendation"], "intent",
                                  note="'קר לי בבוקר' mapped to intended_use=work; one overshirt shown. Honest about the mismatch, "
                                       "then asks to search coats/jackets.")
O["supplement:SUPP-09:r1:t1"] = L("acceptable", note="General question answered briefly; an unneeded search + critic, but the "
                                                     "example (leather vs faux pair, sale price) is correct.")
O["supplement:SUPP-15:r1:t1"] = L("acceptable", stage="drafting", fbq="useful", note="value_not_in_text -> fallback; 3 = oracle.")
for k in ("supplement:SUPP-03:r1:t1", "supplement:SUPP-04:r1:t1", "supplement:SUPP-10:r1:t1", "supplement:SUPP-11:r1:t1"):
    O[k] = L(note="Correct; the critic was called on a conversational reply (cost/latency only).")

labels = {}
for a in rows:
    lab = O.pop(a["key"], None) or L()
    if a["verification"] == "fallback" and lab["fallbackQuality"] is None:
        raise SystemExit(f"fallback without quality label: {a['key']}")
    labels[a["key"]] = lab
if O:
    raise SystemExit(f"unused labels: {list(O)}")
# technical-error turns of the first main run (kept apart, not re-scored automatically)
for k in ("techerr:INTENT-023:r1:t1", "techerr:INTENT-023:r2:t1"):
    labels[k] = L("fail", "n/a", ["technical"], "drafting",
                  note="Anthropic HTTP 400 llm_bad_request on the draft call; run stopped by the 3-consecutive-error guard.")
(live / "labels.json").write_text(json.dumps({"grader": "single grader (Claude), against R2.2 catalog + package intents",
                                              "turns": labels}, ensure_ascii=False, indent=1), encoding="utf-8")
print(len(labels))
