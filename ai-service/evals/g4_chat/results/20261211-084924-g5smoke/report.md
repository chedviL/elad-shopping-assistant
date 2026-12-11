# G4 — live chat scenarios (anthropic/claude-sonnet-5-5)

```json
{
 "turns": 2,
 "intent": "2/2",
 "search": "2/2",
 "reply": "0/2",
 "roundtrip": "0/2",
 "factsTransferred": "2/2",
 "llmCallsPerTurn": 3.0,
 "latencyMs": {
  "turnP50": 16441.3,
  "turnP95": 20992.8,
  "llmCallP50": 4096.2,
  "llmCallP95": 8170.4,
  "toolP50": 891.5
 },
 "costUsd": 0.1089,
 "llm": "anthropic/claude-sonnet-5-5",
 "maxCostUsd": 0.3
}
```

## S1.1 (structured) — תיק גב שחור עד 250 שקל
checks: intent=✓ search=✓ reply=✗ roundtrip=✗ factsTransferred=✓; stop=final; llm calls=['tool_call:search_products', 'final', 'audit']; 20993 ms; $0.0631
- tool `search_products` [ok] mode=structured status=success semanticError=None
  - arguments: `{"branches": [{"must": [{"field": "category", "operator": "eq", "sourceText": "תיק גב", "values": ["backpacks"]}, {"field": "color", "operator": "eq", "sourceText": "שחור", "values": ["black"]}, {"field": "effective_price", "operator": "lte", "sourceText": "עד 250 שקל", "values": ["250"]}]}]}`
  - coverage: `{"eligibleProducts": 1, "eligibleProductsRef": "count.eligible", "shown": 1, "allEligibleShown": true, "hasMore": false, "textRequirementsChecked": true, "semanticRanking": "not_requested"}` warnings=[]
  - c1 תיק גב מתגלגל בגישת צד [backpacks]  structured_pass notVerified=[]
- **answer (answer):** מצאתי תיק גב שחור אחד שמתאים לבקשה שלך: תיק גב מתגלגל בגישת צד, במחיר 209.90 ₪ ש"ח.

הוא עשוי קנבס, כולל שני תאים ותא למחשב נייד עד 15.6 אינץ', ולפי התיאור הוא מיועד לגברים שנוסעים לעבודה. שימו לב שנשארה יחידה אחת במלאי. רוצה שאחפש גם אפשרויות בצבעים אחרים?

## H1.1 (hybrid) — נעלי נשים נוחות ליום עבודה ארוך
_G3 miss (heels first): does intent + structured attributes change the ranking, and why_
checks: intent=✓ search=✓ reply=✗ roundtrip=✗ factsTransferred=✓; stop=fallback:finding_not_removable; llm calls=['tool_call:search_products', 'final', 'audit']; 16441 ms; $0.0458
- tool `search_products` [ok] mode=hybrid_structured_semantic status=success semanticError=None
  - arguments: `{"branches": [{"must": [{"field": "category", "operator": "eq", "sourceText": "נעלי", "values": ["footwear"]}, {"field": "attribute.target_audience", "operator": "contains", "sourceText": "נשים", "values": ["women"]}, {"field": "attribute.intended_use", "operator": "contains", "sourceText": "יום עבודה", "values": ["work"]}]}], "preferences": [{"field": "attribute.cushioning", "operator": "in", "sourceText": "נוחות ליום עבודה ארוך", "values": ["high", "moderate"]}], "semanticQuery": "נעליים נוחות לעמידה והליכה ליום עבודה ארוך"}`
  - coverage: `{"eligibleProducts": 4, "eligibleProductsRef": "count.eligible", "shown": 4, "allEligibleShown": true, "hasMore": false, "textRequirementsChecked": true, "semanticRanking": "used"}` warnings=[]
  - c1 נעלי עקב רחב עם חרטום מרובע ושפה תחומה [heels]  structured_pass notVerified=[]
  - c2 נעלי עקב רחב עם חרטום מרובע [heels]  structured_pass notVerified=[]
  - c3 נעלי עקב ברצועת גב [heels]  structured_pass notVerified=[]
  - c4 נעלי עקב ברצועת גב עם חריץ בסוליה [heels]  structured_pass notVerified=[]
- **answer (fallback):** לפי התנאים שזוהו מצאתי 4 מוצרים מתאימים. הנה כמה מהם:
• נעלי עקב רחב עם חרטום מרובע ושפה תחומה – 359.90 ₪
• נעלי עקב רחב עם חרטום מרובע – 659.90 ₪
• נעלי עקב ברצועת גב – 414.90 ₪
