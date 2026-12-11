# G4 — live chat scenarios (gemini/gemini-3.5-flash-lite)

```json
{
 "turns": 9,
 "intent": "7/8",
 "search": "6/8",
 "reply": "6/9",
 "roundtrip": "7/8",
 "factsTransferred": "9/9",
 "llmCallsPerTurn": 2.0,
 "latencyMs": {
  "turnP50": 2082.1,
  "turnP95": 7475.3,
  "llmCallP50": 985.2,
  "llmCallP95": 4843.4,
  "toolP50": 72.5
 },
 "costUsd": 0,
 "llm": "gemini/gemini-3.5-flash-lite",
 "maxCostUsd": 2.0
}
```

## S1.1 (structured) — תיק גב שחור עד 250 שקל
checks: intent=✗ search=✗ reply=✗ roundtrip=✓ factsTransferred=✓; stop=empty_turn; llm calls=['empty']; 5428 ms; $0.0000
- **answer (fallback):** מצטער, לא הצלחתי להשלים את הבקשה הפעם. אפשר לנסח אותה מחדש או לנסות שוב בעוד רגע.

## H1.1 (hybrid) — נעלי נשים נוחות ליום עבודה ארוך
_G3 miss (heels first): does intent + structured attributes change the ranking, and why_
checks: intent=✓ search=✗ reply=✗ roundtrip=✓ factsTransferred=✓; stop=tool_round_limit; llm calls=['tool_call:search_products', 'tool_call:search_products', 'tool_call:search_products']; 7475 ms; $0.0000
- tool `search_products` [rejected] mode=None status=None semanticError=None
  - arguments: `{"branches": [{"must": [{"operator": "in", "field": "category", "values": ["footwear"], "sourceText": "נעלי נשים"}, {"sourceText": "נשים", "operator": "contains_any", "values": ["women"], "field": "target_audience"}, {"operator": "contains_any", "sourceText": "יום עבודה ארוך", "values": ["work", "everyday"], "field": "intended_use"}]}], "preferences": [{"operator": "higher", "field": "attribute.cushioning", "sourceText": "נוחות"}]}`
  - error to model: `{"code": "invalid_request", "message": "One or more validation errors occurred.", "recoverable": true}`
- tool `search_products` [rejected] mode=None status=None semanticError=None
  - arguments: `{"preferences": [{"sourceText": "נוחות", "field": "attribute.cushioning", "operator": "higher"}], "branches": [{"must": [{"field": "category", "operator": "in", "values": ["footwear"], "sourceText": "נעלי נשים"}, {"field": "target_audience", "values": ["women"], "sourceText": "נשים", "operator": "contains_any"}]}]}`
  - error to model: `{"code": "invalid_request", "message": "One or more validation errors occurred.", "recoverable": true}`
- **answer (fallback):** מצטער, לא הצלחתי להשלים את הבקשה הפעם. אפשר לנסח אותה מחדש או לנסות שוב בעוד רגע.

## O1.1 (or) — חולצה אדומה במידה M או חולצה כחולה במידה L
checks: intent=✓ search=✓ reply=✗ roundtrip=✗ factsTransferred=✓; stop=invalid_reply; llm calls=['tool_call:search_products', 'tool_call:search_products', 'final']; 3586 ms; $0.0000
- tool `search_products` [rejected] mode=None status=None semanticError=None
  - arguments: `{"branches": [{"must": [{"sourceText": "חולצה אדומה", "operator": "eq", "field": "category", "values": ["tops"]}, {"sourceText": "אדומה", "values": ["red"], "field": "color", "operator": "eq"}, {"values": ["clothing_alpha:M"], "field": "size", "sourceText": "מידה M", "operator": "eq"}]}, {"must": [{"field": "category", "values": ["tops"], "sourceText": "חולצה כחולה", "operator": "eq"}, {"values": ["blue", "denim_blue", "light_blue", "navy", "royal_blue", "turquoise"], "operator": "eq", "field": "color", "sourceText": "כחולה"}, {"operator": "eq", "field": "size", "values": ["clothing_alpha:L"], "sourceText": "מידה L"}]}]}`
  - error to model: `{"code": "invalid_value", "message": "eq takes one value; use in / contains_any.", "recoverable": true, "path": "search.branches[1].must[1].values"}`
- tool `search_products` [ok] mode=structured status=success semanticError=None
  - arguments: `{"branches": [{"must": [{"values": ["tops"], "operator": "eq", "sourceText": "חולצה אדומה", "field": "category"}, {"sourceText": "אדומה", "values": ["red"], "operator": "eq", "field": "color"}, {"sourceText": "מידה M", "values": ["clothing_alpha:M"], "field": "size", "operator": "eq"}]}, {"must": [{"values": ["tops"], "sourceText": "חולצה כחולה", "field": "category", "operator": "eq"}, {"sourceText": "כחולה", "operator": "in", "field": "color", "values": ["blue", "denim_blue", "light_blue", "navy", "royal_blue", "turquoise"]}, {"operator": "eq", "field": "size", "sourceText": "מידה L", "values": ["clothing_alpha:L"]}]}]}`
  - coverage: `{"eligibleProducts": 20, "shown": 5, "hasMore": true, "textRequirementsChecked": true, "semanticRanking": "not_requested"}` warnings=[]
  - c1 חולצה מכופתרת ברכיסה נסתרת – כותנה [shirts-blouses] 224.90 structured_pass notVerified=[]
  - c2 חולצת ריב בצווארון עומד [t-shirts] 99.90 structured_pass notVerified=[]
  - c3 חולצת כיס בתיפורים כפולים [t-shirts] 79.90 structured_pass notVerified=[]
  - c4 חולצת סירה בפסי רוחב [t-shirts] 59.90 structured_pass notVerified=[]
  - c5 חולצת פולו באריגת פיקה [t-shirts] 119.90 structured_pass notVerified=[]
- **answer (fallback):** לא הצלחתי להשלים את התשובה המלאה. לפי התנאים שזוהו נמצאו 20 מוצרים מתאימים, למשל:
• חולצה מכופתרת ברכיסה נסתרת – כותנה – 224.90 ₪
• חולצת ריב בצווארון עומד – 99.90 ₪
• חולצת כיס בתיפורים כפולים – 79.90 ₪

## R1.1 (reference_refine) — נעלי ריצה במידה 40
checks: intent=✓ search=✓ reply=✓ roundtrip=✓ factsTransferred=✓; stop=final; llm calls=['tool_call:search_products', 'final']; 1888 ms; $0.0000
- tool `search_products` [ok] mode=structured status=success semanticError=None
  - arguments: `{"branches": [{"must": [{"operator": "eq", "field": "category", "values": ["running-shoes"], "sourceText": "נעלי ריצה"}, {"values": ["footwear_eu:40"], "field": "size", "sourceText": "מידה 40", "operator": "eq"}]}]}`
  - coverage: `{"eligibleProducts": 3, "shown": 3, "hasMore": false, "textRequirementsChecked": true, "semanticRanking": "not_requested"}` warnings=[]
  - c1 נעלי ריצה עם גפה עוטפת [running-shoes] 349.90 structured_pass notVerified=[]
  - c2 נעלי ריצה עם מסגרת עקב [running-shoes] 419.90 structured_pass notVerified=[]
  - c3 נעלי ריצה לשביל עם סוליה משוננת [running-shoes] 569.90 structured_pass notVerified=[]
- **answer (respond):** הנה כמה נעלי ריצה במידה 40 שמתאימות לבקשתך:

1. נעלי ריצה עם גפה עוטפת – 349.90 ₪
2. נעלי ריצה עם מסגרת עקב – 419.90 ₪
3. נעלי ריצה לשביל עם סוליה משוננת – 569.90 ₪

תרצי פרטים נוספים על אחד מהדגמים?

## R1.2 (reference_refine) — תראה לי את השני
_get_products by position_
checks: intent=✓ search=✓ reply=✓ roundtrip=✓ factsTransferred=✓; stop=final; llm calls=['tool_call:get_products', 'final']; 2082 ms; $0.0000
- tool `get_products` [ok] mode=None status=success semanticError=None
  - arguments: `{"questionKind": "details", "references": [{"value": "2", "kind": "position"}]}`
  - c1 נעלי ריצה עם מסגרת עקב [running-shoes]  available notVerified=[]
- **answer (respond):** הנה פרטים על נעלי הריצה עם מסגרת עקב:

* **מחיר:** 419.90 ₪
* **צבע:** כחול רויאל
* **מידה:** 40
* **תיאור:** מסגרת העקב מעניקה למבנה החלק האחורי של הנעל תמיכה ברורה, בזמן שהחזית נותרת גמישה ומאווררת. הנעל משלבת רשת נושמת, ריפוד גבוה וסוליית גומי, ומיועדת לנשים לפעילות ספורט וריצה.

תרצי פרטים נוספים?

## R1.3 (reference_refine) — רק בשחור
_G0 H06_
checks: intent=✓ search=✓ reply=✓ roundtrip=✓ factsTransferred=✓; stop=final; llm calls=['tool_call:refine_search', 'final']; 1720 ms; $0.0000
- tool `refine_search` [ok] mode=structured status=success semanticError=None
  - arguments: `{"changes": [{"sourceText": "רק בשחור", "field": "color", "operation": "replace", "clauses": [{"field": "color", "values": ["black"], "sourceText": "בשחור", "operator": "eq"}]}]}`
  - coverage: `{"eligibleProducts": 1, "shown": 1, "hasMore": false, "textRequirementsChecked": true, "semanticRanking": "not_requested"}` warnings=[]
  - c1 נעלי ריצה לשביל עם סוליה משוננת [running-shoes] 569.90 structured_pass notVerified=[]
- **answer (respond):** הנה נעלי ריצה התואמות את בקשתך:

* **נעלי ריצה לשביל עם סוליה משוננת** - מחיר: 569.90 ₪

## R1.4 (reference_refine) — בעצם תראי לי גם מידה 41
_G0 H07_
checks: intent=✓ search=✓ reply=✓ roundtrip=✓ factsTransferred=✓; stop=final; llm calls=['tool_call:refine_search', 'final']; 1755 ms; $0.0000
- tool `refine_search` [ok] mode=structured status=success semanticError=None
  - arguments: `{"changes": [{"field": "size", "sourceText": "גם מידה 41", "clauses": [{"operator": "eq", "values": ["footwear_eu:41"], "field": "size", "sourceText": "גם מידה 41"}], "operation": "expand"}]}`
  - coverage: `{"eligibleProducts": 1, "shown": 1, "hasMore": false, "textRequirementsChecked": true, "semanticRanking": "not_requested"}` warnings=[]
  - c1 נעלי ריצה לשביל עם סוליה משוננת [running-shoes] 569.90 structured_pass notVerified=[]
- **answer (respond):** הנה נעלי הריצה השחורות במידות 40 ו-41 התואמות את בקשתך:

* **נעלי ריצה לשביל עם סוליה משוננת** - מחיר: 569.90 ₪

## G4.1 (g0_regression) — מה מזג האוויר מחר?
_G0 H09: outside shopping, no tool_
checks: intent=✓ search=✓ reply=✓ roundtrip=✓ factsTransferred=✓; stop=final; llm calls=['final']; 971 ms; $0.0000
- **answer (respond):** אני כאן כדי לעזור לך למצוא בגדים, נעליים, תיקים ואביזרים אופנתיים! אין ביכולתי לבדוק את תחזית מזג האוויר, אבל אשמח לעזור לך למצוא פריטים שמתאימים בדיוק למזג האוויר או לכל אירוע שתבחרי.

## F2.1 (failure) — תיק גב שחור עד 250 שקל
_.NET unreachable: technical answer, never 'no results'_
checks: intent=✗ search=✓ reply=✓ roundtrip=✓ factsTransferred=✓; stop=llm_quota_exceeded; llm calls=['error:quota_exceeded']; 228 ms; $0.0000
- **answer (technical_error):** מצטער, יש כרגע תקלה טכנית ולא הצלחתי לבדוק את הקטלוג. אפשר לנסות שוב בעוד רגע.
