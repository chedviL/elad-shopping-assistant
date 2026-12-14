# חוזה ה-API הציבורי לצד Angular

המסמך מיועד לשיחת הפיתוח של Angular. הוא מתאר את מה שהשרת מחזיר בפועל. שמות השדות נעולים בבדיקה
`ConversationApiTests.The_public_json_has_exactly_the_documented_fields`: שינוי בחוזה מפיל אותה.
המסמך לא מתכנן UI.

## עקרונות

- Angular מדבר **רק** עם .NET, בנתיבים יחסיים (`/api`, `/health`). בפיתוח, `frontend/proxy.conf.json` מעביר אותם
  ל-`http://localhost:5080`.
- שירות ה-Python פנימי בלבד. אין גישה אליו מהדפדפן, וגם לא לנתיבי `/internal/*`.
- הלקוח **לא מחשב** מחירים, מבצעים, התאמה, מלאי או סדר. כל ערך מוצג כמו שהשרת החזיר.
- הלקוח **לא שולח** הקשר. אין לשלוח רשימת מוצרים, חיפוש פעיל, היסטוריה או מזהה משתמש: השרת מתעלם מהם
  (בדיקה: `Context_sent_by_the_client_is_ignored_the_server_builds_it`). ההקשר נשמר בשרת לכל שיחה ולכל בעלים.
- טקסט התשובה הוא **טקסט רגיל**. אין להציג אותו כ-HTML (לא `innerHTML`, לא `bypassSecurityTrust*`). Interpolation
  רגיל של Angular (`{{ text }}`) מספיק. שורות חדשות (`\n`) מפרידות פסקאות ושורות ברשימה: להציג עם
  `white-space: pre-line`, או לפצל לפי `\n`.

## זהות ושיחה

- **התחברות חובה** (פירוט מלא: [AUTHENTICATION.md](AUTHENTICATION.md)). כל נקודות הקצה של הקטלוג והשיחות דורשות
  משתמש מחובר. בלי חיבור מתקבלת ‏401 `not_authenticated` (ProblemDetails, לא HTML ולא הפניה).
- הסשן הוא עוגייה מוצפנת `__Host-forma_session` ‏(`HttpOnly`, ‏`Secure`, ‏`SameSite=Strict`, ‏`Path=/`) שהשרת מנפיק
  ב-`POST /api/auth/login`. JavaScript לא קורא אותה, ואין טוקן ב-localStorage. הבקשות הן same-origin: אין להגדיר
  `withCredentials` ואין לשלוח לדומיין אחר.
- **CSRF:** כל פעולה משנה (login, logout, יצירה, שליחה, מחיקה, מחיקת הכול) דורשת את הכותרת `X-XSRF-TOKEN`. ה-HttpClient
  של Angular מעתיק אותה לבד מהעוגייה `XSRF-TOKEN`, שהשרת מחדש ב-`GET /api/auth/me` וב-login/logout. טוקן חסר או ישן
  מקבל ‏400 `csrf_failed`.
- שיחה של משתמש אחר מתנהגת בדיוק כמו שיחה שלא קיימת: ‏404 `conversation_not_found`. עוגיית הבעלים האנונימית של שלב 5
  (`elad_owner`) בוטלה ואינה מעניקה גישה לשום דבר.

## נקודות קצה

| שיטה ונתיב | תפקיד | תשובה מוצלחת |
|---|---|---|
| `GET /api/auth/me` | מי מחובר (אנונימי מותר). מחדש את טוקן ה-CSRF | ‏200 + `{authenticated, user}` |
| `POST /api/auth/login` | התחברות `{email, password}` | ‏200 + סשן, ‏401 `invalid_credentials`, ‏429 |
| `POST /api/auth/logout` | ניתוק וביטול הסשן בשרת | ‏204 |
| `GET /api/auth/demo-accounts` | חשבונות ההדגמה (ריק כשכבוי) | ‏200 + `[{label, email, password}]` |
| `GET /api/conversations?cursor&limit` | השיחות של המשתמש, האחרונה שעודכנה ראשונה | ‏200 + `{items, nextCursor}` |
| `DELETE /api/conversations/{id}` | מחיקת שיחה אחת של המשתמש | ‏204, ‏404 |
| `DELETE /api/conversations` | מחיקת כל השיחות של המשתמש | ‏200 + `{deleted}` |
| `POST /api/conversations` | יוצר שיחה למשתמש המחובר. בלי גוף בקשה | ‏201 + `Conversation` |
| `GET /api/conversations/{id}` | השיחה עם כל ההודעות. כאן מתרעננים גם קישורי התמונות | ‏200 + `Conversation` |
| `POST /api/conversations/{id}/messages` | תור אחד: הודעת לקוח ותשובה מאומתת | ‏200 + `Turn` |
| `GET /api/catalog/categories` | עץ הקטגוריות הגלויות, עם מספר המוצרים בכל תת-עץ | ‏200 + `CategoryTree` |
| `GET /api/catalog/products?category&page&pageSize` | דף מוצרים, בכל הקטלוג או בתת-עץ של קטגוריה | ‏200 + `ProductPage` |
| `GET /api/catalog/products/{slug}` | דף מוצר: צבעים, מידות, כל ה-SKU, תמונות ומפרט | ‏200 + `ProductDetails` |
| `GET /health/live`, `GET /health/ready` | בריאות התהליך / מוכנות (DB) | ‏200 |

### שליחת הודעה

```json
POST /api/conversations/3f1c…/messages
Content-Type: application/json

{ "clientMessageId": "c-7d0e2b9a", "text": "אני מחפשת נעלי ספורט לבנות במידה 38 עד 300 ש״ח" }
```

- `clientMessageId`: מזהה שהלקוח מייצר להודעה, ‏1–64 תווים `[A-Za-z0-9-]`. משמש ל-idempotency.
  ניסיון חוזר עם אותו מזהה מחזיר את התור שכבר נשמר, בלי קריאה נוספת ל-AI.
- `text`: עד 2000 תווים, לא ריק.

### `Turn` (תשובה ל-POST messages)

הדוגמה בנויה על נתוני בדיקת האינטגרציה (AI מדומה, צנרת .NET ו-PostgreSQL אמיתיים). שמות השדות מדויקים.

```json
{
  "conversationId": "3f1c9c4e-2a7b-4d7e-9a51-0c3e5f8b6d21",
  "userMessage": {
    "id": "…", "role": "user", "text": "אני מחפשת נעלי ספורט לבנות במידה 38 עד 300 ש״ח",
    "createdAt": "2026-12-12T17:31:02.114+00:00", "clientMessageId": "c-7d0e2b9a",
    "kind": null, "verification": null, "resultStatus": null, "products": [], "listUpdate": null, "blocks": null
  },
  "assistantMessage": {
    "id": "…", "role": "assistant",
    "text": "מצאתי זוג אחד במחיר 279.90 ₪.",
    "createdAt": "2026-12-12T17:31:09.870+00:00", "clientMessageId": null,
    "kind": "answer", "verification": "verified", "resultStatus": "success",
    "products": [
      {
        "productId": "7", "productSlug": "p-7", "nameHe": "סניקרס מגרש", "category": "sneakers",
        "variantId": "12", "sku": "SKU-12", "colorName": "לבן", "sizeLabel": "38",
        "effectivePrice": "279.90", "regularPrice": "359.90", "onSale": true, "matchClass": "structured_pass",
        "image": { "url": null, "altText": "נעל לבנה" }
      }
    ],
    "listUpdate": "replace",
    "blocks": [
      { "kind": "text", "text": "מצאתי זוג אחד במחיר 279.90 ₪.", "productId": null, "variantId": null },
      { "kind": "product", "text": null, "productId": "7", "variantId": "12" }
    ]
  },
  "activeListMessageId": "…"
}
```

- `listUpdate` (בהודעות עוזר בלבד): ‏`replace` כשהתשובה הזו היא עכשיו הרשימה הפעילה, ‏`keep` כשהרשימה הקודמת
  נשארת (פרטי מוצר, שאלה על "השני", "תודה", אין התאמות). בהודעות לקוח: ‏`null`.
- `activeListMessageId`: ה-`id` של הודעת העוזר שהכרטיסים שלה הם הרשימה הפעילה כרגע, או `null`. זה אותו מצב
  שהשרת משתמש בו כדי לפרש "השני". הלקוח לא מחליט מתי הרשימה מתחלפת ולא מנתח טקסט: הוא מציג את הכרטיסים של
  ההודעה הזו בראש החנות. ‏`technical_error` אף פעם לא מחליף את הרשימה.
- `blocks` (בהודעות עוזר בלבד, יכול להיות `null`): התשובה המאומתת כרצף של פסקאות וכרטיסים, לפי סדר התצוגה.
  ‏`kind: "text"` הוא פסקה של טקסט פשוט, אף פעם לא HTML. ‏`kind: "product"` הוא הכרטיס מתוך `products` עם אותם
  `productId` ו-`variantId`. הקישור הוא לפי מזהים, לא לפי שם. כל כרטיס מופיע לפני הפסקה הראשונה שמדברת עליו:
  פתיח, כרטיס, הסבר קצר, הכרטיס הבא.
  - **הבטחות השרת:** ‏.NET בודק אותן לפני השמירה, ואם אחת מהן לא מתקיימת הוא שומר `null`:
    - בלוקי ה-text, מחוברים ב-`"\n\n"`, שווים בדיוק ל-`text`;
    - כל כרטיס מ-`products` מופיע פעם אחת בדיוק, ובאותו סדר. לכן "השני" הוא הכרטיס השני גם על המסך.
  - **מתי `null`:** בהודעות לקוח, בתשובות גיבוי, בתשובות בלי כרטיסים ובהודעות שנשמרו לפני ההרחבה. במקרים
    האלה הלקוח מציג את הטקסט ואחריו את הכרטיסים, כמו קודם.

### `Conversation`

```json
{ "id": "3f1c…", "title": "נעלי ריצה לבנות…" /* או null עד התור הראשון */, "createdAt": "…", "updatedAt": "…", "messages": [ /* Message, לפי הסדר */ ], "activeListMessageId": "…" }
```

אחרי רענון דף, `activeListMessageId` מכאן משחזר את הרשימה בראש החנות (בדיקה:
`The_browser_sees_which_reply_holds_the_active_list_and_it_survives_a_reload`).

## קטלוג (חזית החנות)

קריאה בלבד ובלי AI, למשתמש מחובר בלבד (‏401 בלי סשן). אותם כללים: מחירים כמחרוזות `"0.00"`, הלקוח לא מחשב כלום.

- `CategoryTree`: ‏`{ roots: [{ slug, nameHe, productCount, children: [...] }] }`. קטגוריות נסתרות או ריקות לא מופיעות.
  ‏`productCount` סופר מוצרים פעילים בכל תת-העץ.
- `ProductPage`: ‏`{ items, page, pageSize, totalCount, category }`. ברירת מחדל `pageSize=24`, מקסימום 48.
  שגיאות: ‏400 `invalid_page` / `invalid_page_size`, ‏404 `category_not_found`.
- כל פריט (`ProductSummary`) מציג **SKU מייצג אחד** (`variant`): הזול ביותר שבמלאי וש**לצבע שלו יש תמונה**; אחרת
  הזול שבמלאי; אחרת הזול הפעיל. ‏`priceFrom=true` כשזה המחיר הנמוך במלאי ויש SKU במחיר אחר (מציגים "החל מ־").
  ‏`colors` הם כל הצבעים הפעילים (`code`, ‏`nameHe`, ‏`hex`), ‏`inStock` לפי כל ה-SKU.
- `ProductDetails`: ‏`breadcrumb`, ‏`colors`, ‏`sizes` (לפי `sortOrder`), ‏`variants` (כל SKU פעיל: צבע, מידה, מחירים,
  `inStock`), ‏`images` (כל אחת עם `colorCode` או `null` לתמונה כללית), ‏`attributes` (תוויות בעברית, לפי סדר
  הרישום; המותג מוצג בנפרד), ו-`defaultVariantId`. בחירת צבע+מידה בלקוח היא **חיפוש של SKU קיים** ב-`variants`,
  לא חישוב. ‏404 `product_not_found` למוצר לא פעיל או בקטגוריה נסתרת.
- קישורי תמונות נחתמים בכל קריאה, כמו בשיחה. בשגיאת טעינה טוענים שוב את אותו משאב.

### כרטיס מוצר (`products[]`)

- כל כרטיס הוא **SKU אחד**: ‏`variantId`, ‏`sku`, ‏`colorName`, ‏`sizeLabel` והמחירים שייכים תמיד לאותו וריאנט.
  אין לערבב ביניהם ואין להשלים ערכים מכרטיס אחר.
- מחירים הם מחרוזות עשרוניות בשקלים (`"279.90"`). ‏`effectivePrice` הוא המחיר לתשלום.
  ‏`regularPrice` מופיע רק כשיש מבצע, ואז `onSale=true`. אין לחשב אחוז הנחה בצד הלקוח.
- הכרטיסים נבנים בקוד השרת מנתונים חיים שנבדקו בתור הזה, ולא מהטקסט של המודל. הסדר שלהם הוא הסדר שבו
  הלקוח יכול להפנות ("הראשון", "השני").
- `matchClass` הוא מידע פנימי-למחצה על אופן ההתאמה (`structured_pass` ‏/ `semantic_*`). אפשר להתעלם ממנו בתצוגה.
- `image`: התמונה של הצבע של ה-SKU, או תמונה כללית של המוצר. אף פעם לא תמונה של צבע אחר
  (`ProductImageSelection.ForColor`, ‏docs/IMAGES.md).
  - `image = null`: אין תמונה למוצר. מציגים placeholder.
  - `image.url = null`: יש תמונה, אבל אין כרגע URL חתום. מציגים placeholder עם `altText`. זה המצב עד שחתימת
    GCS תופעל (נדרשת הרשאת IAM לפי docs/IMAGES.md, טרם אושרה).
  - `url` הוא Signed URL קצר-מועד. בשגיאת טעינה (פג תוקף) קוראים שוב ל-`GET /api/conversations/{id}`,
    שמחזיר קישורים חדשים. `<img>` לא צריך CORS. מומלץ `loading="lazy"` ו-`alt` מתוך `altText`.

## מצבי תשובה

`kind` קובע את מצב התצוגה. ‏`verification` אומר איך הטקסט נבדק לפני שהוצג.

| `kind` | משמעות | מה להציג |
|---|---|---|
| `answer` | תשובה עם מוצרים או עובדות מהחנות | טקסט + כרטיסים (אם יש) |
| `respond` | שיחה רגילה (שלום, תודה, מה אפשר לעשות) | טקסט בלבד |
| `clarify` | שאלת הבהרה אחת | טקסט. השדה ממשיך להיות פתוח לתשובה |
| `unsupported` | בקשה מחוץ לתחום החנות | טקסט |
| `fallback` | השרת החליף את הטיוטה בטקסט דטרמיניסטי ישר (למשל "לא מצאתי…", או רשימה מאומתת) | טקסט + כרטיסים (אם יש) |
| `technical_error` | תקלה זמנית אחרי שהתור התחיל | טקסט + הצעה לנסות שוב |

`verification`: ‏`verified` (כל הבדיקות עברו) · `repaired` (פסקה שנכשלה נמחקה, השאר עבר) · `not_required`
(שיחה בלי עובדות חנות) · `fallback` (טקסט שרת) · `not_verified` (תקלה טכנית, אין טקסט לאמת).
אין צורך להציג את הערך הזה ללקוח. הוא שימושי לניטור.

`resultStatus` (כשהיה חיפוש): ‏`success` · `no_matches` (אין מוצר שעומד בכל התנאים. זו לא תקלה) ·
`insufficient_evidence` · `incomplete_search` · `null`.

"לא נמצא" (`no_matches`) אינו שגיאה. הוא מגיע כ-200 עם טקסט שמסביר אילו תנאים לא התקיימו יחד.

## שגיאות

כל שגיאה היא ProblemDetails עם `code` יציב ו-`correlationId`. כותרת התשובה `X-Correlation-Id` זהה ל-`correlationId`.
להציג הודעה כללית בעברית ולשמור את `correlationId` לתמיכה. אין stack trace ואין פרטים פנימיים.

```json
{ "type": "…", "title": "Conversation not found.", "status": 404,
  "code": "conversation_not_found", "correlationId": "167b08d1fcab454c825b6661eb5667d1" }
```

| סטטוס | `code` | פעולה בצד הלקוח |
|---|---|---|
| 400 | `empty_message`, `message_too_long`, `invalid_client_message_id` | לתקן קלט. לא לנסות שוב כמו שהוא |
| 404 | `conversation_not_found` | להתחיל שיחה חדשה |
| 409 | `turn_in_progress` (אותו `clientMessageId` עדיין בטיפול) | להמתין ולנסות שוב **עם אותו** מזהה |
| 409 | `conversation_busy` (הודעה אחרת בטיפול) | להמתין לתשובה הקודמת. לא לשלוח במקביל |
| 409 | `turn_expired` | לשלוח שוב (אותו מזהה) |
| 429 | `rate_limited` (+ כותרת `Retry-After`) | להמתין את מספר השניות |
| 503 | `ai_service_unavailable` וכו' | לא נשמר דבר. אפשר לנסות שוב עם אותו מזהה |

מגבלות ברירת מחדל: ‏10 הודעות לדקה לבעלים, ‏10 שיחות חדשות לדקה ל-IP, ‏120 בקשות `/api` לדקה ל-IP.

## זמנים, ביטול ומצב ישן

- תור אורך בדרך כלל כמה שניות עד כ-25 שניות. ל-AI יש deadline פנימי של 25 שניות, ול-.NET יש timeout של 60 שניות.
  מומלץ timeout בצד הלקוח של כ-70 שניות.
- **אין streaming של טקסט לא מאומת.** בזמן ההמתנה מציגים מצב טעינה כללי בלבד ("מחפש…").
- **הודעה אחת בכל פעם.** לנעול את שדה השליחה עד שמגיעה תשובה או שגיאה.
- ביטול (ניתוק / `unsubscribe`) לא שומר דבר. הטיפול בתור משתחרר. ניסיון חוזר עם **אותו** `clientMessageId` בטוח:
  אם התור כבר נשמר, הוא מוחזר כמו שהוא.
- מצב ישן: אחרי רענון דף, או כשיש ספק, `GET /api/conversations/{id}` הוא מקור האמת להודעות ולכרטיסים.
  אין לשמור כרטיסים או מחירים ב-localStorage כמידע עדכני. ‏`id` השיחה מותר לשמור.
- מחירים ומלאי נכונים לרגע התשובה. כרטיס ישן בהיסטוריה משקף את מה שהוצג אז.

## הפניות בין הודעות

הלקוח יכול לכתוב "השני", "מה המחיר של הראשון?". השרת מפרש לפי **רשימת המוצרים האחרונה שהוצגה מחיפוש**,
בסדר שבו הוצגה. פרטי מוצר בודד, "תודה" או תשובה בלי כרטיסים לא מחליפים את הרשימה. ל-Angular אין חלק בפירוש:
מציגים את הכרטיסים בסדר שהתקבל, וממספרים רק את הרשימה ש-`activeListMessageId` מצביע עליה.

## הרצה מקומית ובדיקה בלי Angular

```powershell
./scripts/init-env.ps1                 # פעם אחת: .env עם סודות מקומיים
docker compose up -d --build           # postgres + api (http://localhost:5080) + ai-service (פנימי)
./scripts/smoke.ps1
```

בדיקה ידנית מקצה לקצה (בפיתוח העוגייה לא מסומנת `Secure`, לכן היא עובדת ב-http מקומי):

```powershell
curl.exe -s -c c.txt -b c.txt -X POST http://localhost:5080/api/conversations
curl.exe -s -c c.txt -b c.txt -H "Content-Type: application/json" `
  -d '{"clientMessageId":"m-1","text":"נעלי ספורט לבנות במידה 38 עד 300"}' `
  http://localhost:5080/api/conversations/<id>/messages
```

תשובה אמיתית מהמודל עולה כסף (Claude + Gemini embeddings). לבדיקות UI אוטומטיות יש להשתמש במוק לפי החוזה הזה,
לא בשרת אמיתי.

## מחוץ לחוזה (לא להסתמך)

לא מופיעים בתשובות הציבוריות: ה-trace הפנימי, refs (`c1`, `d1`), טיוטות, ממצאי בדיקה, ארגומנטים של כלים,
`activeSearch`, ‏`requestId`. רשימת שיחות לבעלים ומחיקת שיחה עדיין לא קיימות.
