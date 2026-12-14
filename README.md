# FORMA — חנות אופנה עם יועץ קניות חכם בעברית

**FORMA** היא חנות אופנה מקוונת שבה אפשר לכתוב ליועץ בעברית חופשית — "נעלי ספורט לבנות במידה 38 עד 300 ש״ח",
"משהו חם לטיול חורף" — ולקבל מוצרים אמיתיים מהקטלוג: הצבע והמידה המדויקים (SKU אחד), מחיר ומלאי עדכניים
והסבר קצר למה הם מתאימים.

היועץ אינו צ'אט שמחובר למודל שפה. מודל השפה מבין את הבקשה ומנסח את התשובה, אבל **הסינון, המחירים, המלאי
והכרטיסים מגיעים מהשרת ומהמסד**, וכל מספר בטקסט נבדק מול הנתונים לפני שהתשובה מוצגת. תשובה שלא ניתן לאמת
מוחלפת בתשובה בטוחה, ולא בניחוש.

> **המערכת החיה:** https://shopping-api-1026545748360.me-west1.run.app
>
> כניסה עם חשבון הדגמה (מסך הכניסה מציע כרטיס שממלא את הטופס בלחיצה):
> `demo1@forma.example` / `FormaDemo1!` &nbsp;·&nbsp; `demo2@forma.example` / `FormaDemo2!`
>
> החשבונות משותפים לכל המבקרים — לא להזין בהם מידע אישי. הפנייה הראשונה אחרי זמן שקט לוקחת כמה שניות (Cloud Run מתעורר).

![היועץ ממליץ על נעלי ספורט לבנות במידה 38 עד 300 ש״ח; ההמלצות מופיעות גם בחנות](docs/images/advisor-recommendations.png)

<sub>צילום מהמערכת הפרוסה, עם הבקשה מתוך המטלה. כל כרטיס הוא SKU אחד (לבן, מידה 38) עם המחיר והמבצע מהמסד, וההמלצות מוצגות גם בראש החנות.</sub>

---

## תוכן

[המוצר בפעולה](#המוצר-בפעולה) · [המטלה מול המימוש](#המטלה-מול-המימוש) · [ארכיטקטורה](#ארכיטקטורה) ·
[מנוע החיפוש](#הלב-של-הפרויקט-מנוע-החיפוש) · [אמינות התשובות](#אמינות-איך-מונעים-ממודל-השפה-להמציא) ·
[נתונים וקטלוג](#מודל-הנתונים-והקטלוג) · [אבטחה](#אבטחה-ופרטיות) · [ענן ופריסה](#ענן-ופריסה) ·
[בדיקות](#בדיקות-מה-נבדק-בפועל) · [החלטות הנדסיות](#החלטות-הנדסיות-ופשרות-trade-offs) · [מבנה הקוד](#מבנה-הריפוזיטורי) ·
[הרצה מקומית](#הרצה-מקומית) · [מגבלות והמשך](#מגבלות-ומה-הייתי-משפרת) · [מסמכים](#מסמכים-נוספים)

---

## המוצר בפעולה

| יכולת | מה זה אומר בפועל |
|---|---|
| **חיפוש מתוך צורך** | תיאור חופשי ("קר לי בבוקר בדרך לעבודה") הופך לסוגי מוצר, אילוצים והעדפה סמנטית. |
| **אילוצים מדויקים** | קטגוריה, צבע, מידה, תקציב, מלאי ומאפיינים לפי קטגוריה (חומר, עונה, עמידות למים...) — מתקיימים על **אותו SKU**. |
| **שאלות המשך** | "מה ההבדל בין הראשונה לשנייה?", "יש את זה בשחור?", "בעצם עד 400" — שינוי דרישה שומר את שאר התנאים. |
| **אין התאמה** | "מעיל במידה XXL עד 50 ש״ח" מקבל "לא מצאתי" עם התנאים שזוהו, בלי להמציא מוצר או חלופה. |
| **מהשיחה לחנות** | ההמלצות מופיעות בשיחה ובראש החנות; לחיצה פותחת את דף המוצר עם הצבע והמידה שהומלצו. מדף מוצר אפשר "לשאול את היועץ על המוצר". |
| **חנות מלאה** | בית, קטגוריות ותת־קטגוריות, דף מוצר עם צבעים, מידות, מחיר מבצע, מידות שאזלו ותמונות (מ־bucket פרטי). |
| **חשבונות והיסטוריה** | כניסה, "השיחות שלי" (פתיחה ומחיקה), שחזור השיחה אחרי רענון, הפרדה מלאה בין משתמשים. |
| **מובייל ונגישות** | RTL, יועץ במסך מלא בטלפון, ניווט מקלדת, ביטול בקשה באמצע. |

<table>
<tr>
<td width="50%"><img src="docs/images/product-page.png" alt="דף מוצר: צבעים, מידות, מחיר מבצע, מידות שאזלו"><br><sub>דף מוצר: וריאנטים של צבע ומידה, מחיר מבצע; מידות שאזלו אינן ניתנות לבחירה.</sub></td>
<td width="50%"><img src="docs/images/follow-up-and-no-match.png" alt="שאלת השוואה על המוצרים שהוצגו, ובקשה שאין לה התאמה"><br><sub>"מה ההבדל בין הראשונה לשנייה?" נפתר מול הרשימה הפעילה. "מעיל XXL עד 50 ש״ח" — תשובה כנה שאין התאמה, והחנות מסמנת שההמלצות שמוצגות הן מהבקשה הקודמת.</sub></td>
</tr>
</table>

---

## המטלה מול המימוש

| הדרישה במטלה | המימוש | מעבר לדרישה |
|---|---|---|
| עוזר קניות שעונה בעברית חופשית על סמך מלאי ומחירים אמיתיים בלבד | Tool Calling אמיתי מול כלים ב־.NET; הכרטיסים נבנים מהמסד; כל מספר בטקסט מאומת | שכבת אימות לפני פרסום: בדיקה חיה של SKU, מבקר, fallback דטרמיניסטי |
| התנהגות הגיונית כשאין מה להציע | fallback נפרד לכל מצב: אין התאמה, דרישה שלא אומתה, תקלה טכנית, בקשה לא ברורה | לא מוצגת חלופה כאילו היא עומדת בכל הדרישות |
| קטלוג קטן שנוצר לבד (מוצרים, צבעים, מידות, מלאי) | קטלוג R2.2: **291 מוצרים פעילים**, כ־2,000 SKU, 725 תמונות, 51 קטגוריות | חוזה קטלוג, מחולל Registry, כלי import עם ולידציה, מאפיינים דינמיים לפי קטגוריה |
| ממשק Angular | Angular 21: חנות RTL מלאה, פאנל יועץ, כניסה, היסטוריה | מובייל, נגישות, שחזור אחרי רענון, ביטול |
| שירות AI ב־Python שמחובר ל־LLM ועובד עם נתונים אמיתיים | FastAPI: אורקסטרציה, Claude Sonnet (Gemini כגיבוי), Gemini Embeddings | Grounding, ביקורת, תקציבים וזמני תפוגה לכל תור |
| Tools ב־.NET Core (C#) שהמודל משתמש בהם | `search_products`, `refine_search`, `get_products` (למודל) ו־`finalize` (לשכבת האימות) | נרמול כוונה וסכמה מול Registry; הלוגיקה העסקית כולה ב־.NET |
| מסד נתונים SQL | PostgreSQL 17 + pgvector, EF Core migrations | חיפוש מובנה וסמנטי באותו מסד, שאילתות פרמטריות בלבד |
| הרצה ב־GCP | Cloud Run (שני שירותים), Cloud SQL, Cloud Storage, Secret Manager, Cloud Build | פריסת candidate ללא תעבורה, בדיקות חיות מתוך Google, rollback מתועד |
| README: הבעיה, הרצה, החלטות, מה לא הושלם, מה הייתי משפרת | המסמך הזה, ועוד [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) | מסמכי ארכיטקטורה, אבטחה, פריסה וממצאים |
| קישור GitHub וקישור לאפליקציה בענן | הריפוזיטורי הזה והקישור למעלה | — |

---

## ארכיטקטורה

```mermaid
flowchart LR
    U(["Browser"]) -->|"HTTPS /api<br/>cookie session + CSRF"| API

    subgraph RUN_API["Cloud Run: shopping-api (public)"]
        API["ASP.NET Core (.NET 10)<br/>public API, Identity, conversations<br/>business tools, Angular from wwwroot"]
    end

    subgraph RUN_AI["Cloud Run: shopping-ai (private)"]
        AI["Python FastAPI<br/>turn orchestration<br/>grounding + audit"]
    end

    API -->|"Google ID token<br/>(invoker: shopping-api only)"| AI
    AI -->|"Google ID token<br/>/internal/tools/*"| API
    AI --> LLM["Claude Sonnet<br/>(Gemini fallback)"]
    AI --> EMB["Gemini embeddings"]
    API -->|"Cloud SQL connector"| DB[("Cloud SQL<br/>PostgreSQL 17 + pgvector")]
    API -->|"V4 signed URLs (IAM signBlob)"| GCS[("Cloud Storage<br/>private image bucket")]
    SM["Secret Manager"] -.-> API
    SM -.-> AI
```

**למה כך:**

- **שלוש אחריויות, שלושה רכיבים.** Angular מדבר רק עם .NET. ‏.NET הוא הבעלים של הנתונים, של הלוגיקה העסקית ושל כל
  הכלים. Python הוא הבעלים של תהליך ה־AI ושל ספקי המודלים — ו**אינו ניגש למסד אף פעם**. מודל השפה לא מריץ SQL
  ולא רואה טבלאות; הוא יכול רק לבקש מכלים מוגדרים, והשרת מאמת את הקלט שלהם.
- **המסד הוא מקור האמת.** מחיר, מלאי, צבע ומידה נקראים מ־PostgreSQL בכל תור. הווקטור משמש רק לדירוג לפי
  משמעות, אף פעם לא כמקור לעובדה מסחרית.
- **שירות ה־AI פרטי.** רק ה־API יכול לקרוא לו, ורק הוא יכול לקרוא לכלים הפנימיים של ה־API (Google ID token עם
  audience וזהות קורא מאומתים). אין מפתחות service account.
- **החלפת ספק לא שוברת את המערכת.** החוזה של הכלים ניטרלי לספק, וההבדלים בין Claude ל־Gemini נשארים במתאם.
  החלפת ה־LLM לא משנה את מרחב ה־Embeddings ולא מחייבת אינדוקס מחדש.

---

## הלב של הפרויקט: מנוע החיפוש

### מה קורה כשכותבים: "נעליים נוחות להליכה, מידה 38, עד 300 ש״ח, אבל לא בשחור"

```mermaid
flowchart TB
    Q["Customer message"] --> M1["1. LLM understands intent and calls a tool<br/>search_products, strict schema"]
    M1 --> N["2. .NET IntentNormalizer maps to the catalog schema<br/>category=shoes, size=38, price<=300, color!=black<br/>'comfortable for walking' -> semantic preference<br/>quoted source checked against the customer's text"]
    N --> S["3. SQL filter at SKU level<br/>all constraints on the same variant, in stock, active"]
    S --> R["4. Semantic ranking inside the eligible set<br/>pgvector cosine distance to the product search document"]
    R --> T["5. Tool result to the model: products + the matching variant"]
    T --> D["6. LLM writes a structured draft<br/>paragraphs reference products, values as placeholders"]
    D --> G["7. Grounding in code<br/>structure, refs, value ownership, raw numbers"]
    G --> F["8. .NET finalize: live recheck<br/>SKU exists, in stock, current price"]
    F --> A["9. Audit: a separate model call<br/>scope claims, 'not found', facts without a tool"]
    A -->|"pass"| P["Answer + cards built by the server"]
    A -->|"one bad paragraph"| X["Delete that paragraph only, if the rest stays coherent"]
    A -->|"cannot verify"| FB["Honest deterministic fallback"]
```

### למה חיפוש וקטורי לבד לא מספיק לחנות

חיפוש סמנטי טוב בשאלה "מה דומה ל'נוח להליכה'", אבל לא יודע לענות על "האם זה במידה 38, לא שחור ומתחת ל־300".
נעל שחורה במידה 37 עשויה להיות "קרובה מאוד" וקטורית ועדיין שגויה לגמרי ללקוחה. לכן ב־FORMA:

1. **קודם סינון מדויק, אחר כך דירוג.** מחיר, מלאי, מידה, צבע, קטגוריה ומאפיינים מובנים הם תנאי SQL.
   הדמיון הסמנטי רק מסדר את מה שכבר עומד בכולם.
2. **הכל על אותו SKU.** "לבן במידה 38 במלאי" חייב להתקיים על וריאנט אחד — לא לבן במידה 40 ושחור במידה 38 של
   אותו מוצר. הכרטיס שמוצג הוא הוריאנט הזה.
3. **שאלות גלובליות לא נענות מ־Top-K.** "הכי זול" או "כמה יש" מחושבים על כל הקבוצה הכשירה, לא על התוצאות
   הראשונות של החיפוש הסמנטי.
4. **חובה מול העדפה.** "עד 300" הוא חובה. "נוח", "אלגנטי", "לטיול" הם העדפות שמשפיעות על הדירוג; הן לא מוחקות
   מוצרים, ולא מוצגות כ"מאומתות" אם אין להן בסיס בנתונים.

### הרכיבים

| רכיב | מה הוא עושה | איפה |
|---|---|---|
| חוזה כלים קשיח | סכמה סגורה לכל כלי; ארגומנט לא חוקי נדחה עם קוד שגיאה, לא "מתוקן" בשקט | [contract.py](ai-service/app/chat/contract.py) |
| Attribute Registry | מאפיינים דינמיים לפי קטגוריה, טיפוסים, אופרטורים וערכים מותרים | [CatalogSchema.cs](backend/Shopping.Application/Search/Structured/CatalogSchema.cs), [חוזה הקטלוג](docs/CATALOG_GENERATION_REVIEW.md) |
| נרמול כוונה | מיפוי מונחים לסכמה, `eq/neq/lt/lte/in/contains`, שלילה שלא מחזירה true על NULL, אימות ציטוט המקור | [IntentNormalizer.cs](backend/Shopping.Application/Search/Structured/IntentNormalizer.cs) |
| Intent Delta | "בעצם עד 400", "גם בכחול" — שינוי דרישה על החיפוש הפעיל (`refine_search`) בלי לאבד את שאר התנאים | [IntentDelta.cs](backend/Shopping.Application/Search/Structured/IntentDelta.cs) |
| חיפוש מובנה + סמנטי | SQL פרמטרי ברמת וריאנט, ומרחק קוסינוס של pgvector באותה שאילתה | [StructuredSearchService.cs](backend/Shopping.Application/Search/Structured/StructuredSearchService.cs), [StructuredSearchQueries.cs](backend/Shopping.Infrastructure/Persistence/StructuredSearchQueries.cs) |
| מסמכי חיפוש | מסמך דטרמיניסטי אחד למוצר (שם, תיאור, מאפיינים) עם hash תוכן וגרסת בונה; וקטור שלא תואם למסמך נפסל | [SearchDocumentBuilder.cs](backend/Shopping.Application/Search/SearchDocumentBuilder.cs), [indexing](ai-service/app/indexing) |
| זכאות (Eligibility) | אותם כללים ב־SQL ובקוד, ונבדקים מול oracle עצמאי על הקטלוג האמיתי | [Eligibility.cs](backend/Shopping.Application/Search/Structured/Eligibility.cs) |
| רשימה פעילה | השרת קובע איזו רשימה מוצגת (`activeListMessageId`); "השנייה" מתפרשת מולה, לא מול זיכרון המודל | [חוזה ה־API](docs/ANGULAR_API_HANDOFF.md) |
| שליפת מוצרים | `get_products` לשאלות על מוצר שהוצג (צבעים, מידות, מלאי), רק עם מזהה מהתור או מהרשימה הפעילה | [GetProductsService.cs](backend/Shopping.Application/Search/Structured/GetProductsService.cs) |
| Finalize | בדיקה חיה של כל SKU מומלץ ושל כל ערך מוצג לפני הפרסום | [FinalizeService.cs](backend/Shopping.Application/Search/Structured/FinalizeService.cs) |
| אורקסטרציה | תור חסום: תקרת קריאות מודל וכלים, תקרת סבבים, deadline לתור; כל פעולה מקבלת את המינימום מהזמן שנשאר | [orchestrator.py](ai-service/app/chat/orchestrator.py) |
| Grounding, ביקורת, fallback | ראו הסעיף הבא | [grounding.py](ai-service/app/chat/grounding.py), [audit.py](ai-service/app/chat/audit.py) |

האפיון המלא של המנוע הוא מסמך עבודה מקומי ולא פורסם בריפוזיטורי. הקוד מתועד ברמת הקובץ, וההחלטות והמדידות לאורך
הדרך נמצאות ב־[docs/PROGRESS.md](docs/PROGRESS.md).

---

## אמינות: איך מונעים ממודל השפה להמציא

מודל שפה יודע לנסח תשובה משכנעת גם כשאין לו מספיק מידע. בחנות זה אומר מחיר שגוי, "במלאי" שאינו נכון או מוצר
שלא קיים. הפרומפט לבדו לא מספיק לזה, ולכן האחריות על העובדות עברה לקוד:

| הסיכון | המנגנון |
|---|---|
| מוצר שלא קיים | המודל יכול להמליץ רק על מוצר מתוצאת כלי **של אותו תור**; הפניה לא מוכרת נדחית. הכרטיסים נבנים בשרת, לא מהטקסט. |
| מחיר או מלאי שגויים | הטקסט כותב ערכים כ־placeholders שמתמלאים מהנתונים. מספר מסחרי חופשי (מחיר, "נשארו 2", אחוז הנחה, ספירה שלא תואמת) נחסם. `finalize` בודק חיה את ה־SKU, המלאי והמחיר. |
| ערך של מוצר אחר | כל ערך שייך למוצר של הפסקה שלו; ערך של מוצר אחר נחסם. |
| טענות היקף ו"לא נמצא" | מבקר בקריאת מודל נפרדת בודק את כל הטקסט שהמודל כתב: "רק", "אין בחנות", עובדה בלי כלי. |
| תשובה שלא ניתן לאמת | מוחקים רק את הפסקה הבעייתית אם השאר קוהרנטי; אחרת fallback דטרמיניסטי שאומר בכנות מה קרה. תקלה טכנית לעולם לא מוצגת כ"אין מוצרים". |
| Prompt Injection | המודל לא ניגש למסד ולא מריץ קוד; הכלים ברשימה סגורה עם סכמה קשיחה; מזהה מוצר שהומצא נדחה; בקשה "תמציא מחיר" נכשלת באימות. נבדק ב־[test_injection.py](ai-service/tests/test_injection.py) ובתורות חיות. |
| לולאות ועלות | תקרת סבבי כלים, תקרת קריאות מודל, deadline לתור, rate limit ב־API. |

**מה זה לא מבטיח:** המבקר עצמו הסתברותי, הבנת הכוונה תלויה במודל, ולא כל תיקוני הפרומפט נמדדו בריצה חיה.
המנגנונים מצמצמים את הסיכון ומעדיפים "לא בטוח" על פני טעות — הם לא מבטיחים אפס טעויות. מה נמצא, מה תוקן ומה
נשאר: [docs/FINDINGS_STATUS.md](docs/FINDINGS_STATUS.md).

---

## מודל הנתונים והקטלוג

```mermaid
erDiagram
    CATEGORY ||--o{ PRODUCT : contains
    PRODUCT ||--|{ VARIANT : "SKU"
    PRODUCT ||--o{ PRODUCT_IMAGE : "per color"
    PRODUCT ||--o{ ATTRIBUTE_VALUE : "category attributes"
    PRODUCT ||--o| SEARCH_DOCUMENT : "text + vector"
    USER ||--o{ CONVERSATION : owns
    CONVERSATION ||--o{ MESSAGE : "turns, active list"
    VARIANT {
        string sku
        string color
        string size
        decimal price
        decimal sale_price
        int stock
    }
```

- **מוצר מול וריאנט.** מוצר נושא שם, תיאור, קטגוריה ומאפיינים; וריאנט (SKU) נושא צבע, מידה, מחיר, מחיר מבצע
  ומלאי. ההמלצה היא תמיד על SKU, כי "יש במלאי" נכון רק לצבע ולמידה מסוימים.
- **מאפיינים דינמיים לפי קטגוריה** דרך Registry (חומר לחולצה, עמידות למים למעיל, נפח לתיק), עם טיפוסים
  ואופרטורים — בלי עמודה לכל מאפיין ובלי JSON חופשי שאי אפשר לסנן לפיו.
- **כתיבה לקטלוג** רק דרך שירותי ה־Application: טרנזקציה אחת ו־advisory lock; ה־import רק מוסיף ואידמפוטנטי.
- **הקטלוג (R2.2)** נוצר לצורך המטלה: 291 מוצרים פעילים, כ־2,000 SKU, 725 תמונות ב־Cloud Storage, 51 קטגוריות
  (ביגוד, הנעלה, תיקים, אקססוריז). מספר המוצרים, הקטגוריות והתמונות נבדק מול האתר החי בבדיקת השחרור.

פירוט הסכמה: [docs/DATABASE.md](docs/DATABASE.md) · תהליך הקטלוג: [docs/CATALOG_IMPORT.md](docs/CATALOG_IMPORT.md).

---

## אבטחה ופרטיות

- **כניסה:** ASP.NET Core Identity עם session בצד השרת. Cookie מסוג `__Host-`, ‏HttpOnly, ‏Secure,
  ‏SameSite=Strict. התנתקות מבטלת את ה־session, כך שעותק של ה־cookie כבר לא עובד.
- **CSRF:** אסימון anti-forgery על כל פעולה שמשנה מצב.
- **בעלות על שיחות:** בדיקת בעלים בכל נתיב; שיחה של משתמש אחר מחזירה 404. אחרי החלפת משתמש לא נשאר על המסך
  דבר מהמשתמש הקודם.
- **ניסיונות כניסה:** הודעת שגיאה כללית, נעילה והגבלת קצב. Rate limit לפי IP ולפי בעלי שיחה, כש־IP הלקוח נלקח
  מה־hop של Google ולא מכותרת שהלקוח שולט בה.
- **שירותים פנימיים:** שירות ה־AI פרטי; הכלים הפנימיים מקבלים רק את הזהות של `shopping-ai`. נתיבי אבחון חסומים
  מחוץ ל־Development, ו־`StartupGuards` מסרב לעלות ב־Production עם הגדרה מסוכנת.
- **סודות:** ב־Secret Manager בלבד; אין מפתחות service account; ה־key ring של Data Protection מוצפן בתעודה
  מ־Secret Manager; קובץ `.env` מקומי ולא ב־Git. משתמש ה־DB של האפליקציה מורשה רק לקריאה וכתיבה בטבלאות.
- **תמונות:** bucket פרטי, URL חתום ל־60 דקות.

פירוט: [docs/AUTHENTICATION.md](docs/AUTHENTICATION.md).

---

## ענן ופריסה

| רכיב | איך הוא בנוי |
|---|---|
| **Cloud Run** | `shopping-api` (ציבורי: .NET + Angular בקונטיינר אחד) ו־`shopping-ai` (פרטי), אזור `me-west1`, scale to zero |
| **Cloud Build** | `deploy.ps1` שולח `git archive HEAD`; הבנייה רצה בענן מה־commit עצמו, ו־tree מלוכלך נדחה. התמונה מתויגת ב־commit |
| **Cloud SQL** | PostgreSQL 17 + pgvector. Migrations רצות כצעד נפרד אחרי `pg_dump` מלא — לעולם לא בעליית השירות |
| **Cloud Storage** | תמונות מוצרים, bucket פרטי |
| **Secret Manager + IAM** | שלוש זהויות שירות (API, AI, Build) עם הרשאות מינימליות |
| **פריסה בטוחה** | revision חדש עולה **בלי תעבורה** (tag `candidate`), נבדק חי, ורק אז `promote.ps1`. Rollback הוא הפניית התעבורה ל־revision הקודם |
| **בדיקות חיות** | `verify.ps1` רץ מתוך Google: health, כותרות אבטחה, נתיבים סגורים, כל הקטגוריות, כל דפי המוצר, כל התמונות החתומות, ודפדפן Chromium אמיתי (מחשב ומובייל) עם תורות יועץ |

פירוט, טבלת ההרשאות ו־rollback כולל הסכמה: [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md).

---

## בדיקות: מה נבדק בפועל

הבדיקות בשלוש שכבות, וההבחנה ביניהן חשובה: בדיקות דטרמיניסטיות מוכיחות שהקוד אוכף את הכללים, אבל לא שהמודל מבין
כל בקשה נכון. לשם כך יש הערכה חיה נפרדת.

**1. בדיקות אוטומטיות של הקוד**

| חבילה | מה היא בודקת |
|---|---|
| .NET Unit | נרמול כוונה, Intent Delta, זכאות, אופרטורים, חוזים |
| .NET Integration | PostgreSQL + pgvector אמיתי ב־Testcontainers (לא InMemory): כניסה, migrations, חוזים, שיחות, בעלות, חנות, הגנות פריסה, נעילת קטלוג |
| מנוע החיפוש על R2.2 | הקטלוג האמיתי מול oracle עצמאי: סטים מלאים, ספירות, אין התאמה בין SKUs שונים; וקטורי Gemini אמיתיים |
| Python | Grounding, חסימת מספרים, הפניות, fallbacks, injection, חוזה הכלים, ניהול מפתחות |
| Angular | רכיבי החנות והיועץ, מצב השיחה, שחזור, החלפת משתמש |

**2. הערכה חיה של מנוע החיפוש.** סט תרחישים (כולל שאלת המטלה בשתי המשמעויות של "לבנות"), הערכה עצמאית בענף נפרד
וביקורת הנדסית חיצונית. ההכרעה האחרונה: **PASS WITH LIMITATIONS**. הממצאים והטיפול בהם:
[docs/FINDINGS_STATUS.md](docs/FINDINGS_STATUS.md) · תרחישי רגרסיה: [docs/REGRESSION_SCENARIOS.md](docs/REGRESSION_SCENARIOS.md).

**3. בדיקות השחרור של הגרסה הפרוסה (14.12.2026)**

| בדיקה | תוצאה |
|---|---|
| Angular: build + unit | 89/89 |
| .NET unit | 271/271 |
| .NET integration (כניסה, migration, חוזים, שיחות, חנות, פריסה) | 104/104; אחרי תיקון forwarded-proto ‏66/66 |
| אבטחה חיה (גישה אנונימית, CSRF, קריאה/כתיבה/מחיקה בין משתמשים, ביטול cookie) | 24/24 |
| קטלוג חי | 291 מוצרים, 51 ספירות קטגוריה, 725/725 תמונות חתומות, bucket פרטי |
| תורות יועץ אמיתיות, כל כרטיס מול דף המוצר החי | 12 תורות: סינון, צורך, תקציב, אין התאמה, שינוי תקציב, השוואה, סירוב להמציא מחיר, שיחה חדשה בלי דליפת הקשר |
| דפדפן (Chromium, מחשב ומובייל) | כניסה, חנות, מוצר, יועץ, ביטול, רענון, היסטוריה, התנתקות, החלפת משתמש |

החבילה המלאה (‏459 בדיקות .NET ו־157 בדיקות חיפוש R2.2, ‏289 בדיקות Python) רצה על ענפי המקור לפני האינטגרציה;
קוד מנוע החיפוש לא שונה בשחרור. אין CI אוטומטי — הבדיקות מורצות ידנית בסקריפטים המתועדים.

---

## החלטות הנדסיות ופשרות (Trade-offs)

| החלטה | למה | המחיר |
|---|---|---|
| **PostgreSQL + pgvector** ולא vector DB נפרד | סינון מדויק ודירוג סמנטי באותה שאילתה, על אותו מקור אמת | סריקה מדויקת ולא ANN — מספיקה ל־~300 מוצרים, תדרוש אינדקס בקטלוג גדול |
| **חיפוש היברידי: סינון ואז דירוג** | עובדות מסחריות לא יכולות להיות "בערך" | העדפות רכות ("נוח") מדורגות ולא מאומתות |
| **השרת מחליט, המודל מנסח** | המודל טוב בהבנה ובניסוח, לא בשמירה על עובדות | שכבת אימות מורכבת; לפעמים fallback במקום תשובה מלאה |
| **אימות בקוד ולא רק בפרומפט** | פרומפט הוא בקשה, לא אכיפה | יותר קוד ובדיקות, וקריאת מודל נוספת למבקר |
| **.NET לכלים, Python ל־AI** | הלוגיקה העסקית במקום אחד; את ה־AI אפשר להחליף בלי לגעת בנתונים | קפיצת רשת נוספת בכל תור |
| **מוצר ו־SKU בנפרד** | "במלאי" ו"מחיר" שייכים לצבע ולמידה | שאילתות מורכבות יותר |
| **מצב השיחה בשרת** | "השנייה" צריכה לעבוד גם אחרי רענון, בלי לסמוך על זיכרון המודל | טבלאות שיחה והרשאות |
| **Claude Sonnet ל־LLM, Gemini ל־Embeddings** | נבחר לפי ניסוי חוזה ומדידות; הפרדה לפי תפקיד | שני ספקים לנהל |
| **"לא מצאתי" כן במקום חלופה** | חלופה שלא נבדקה עלולה להטעות | הלקוחה לא מקבלת הצעה קרובה אוטומטית |

---

## מבנה הריפוזיטורי

| תיקייה | תפקיד |
|---|---|
| [frontend/](frontend/) | Angular 21: `store/` (בית, קטגוריה, מוצר), `advisor/` (פאנל, מצב השיחה), `core/api` (השער היחיד ל־HTTP), `core/layout` |
| [backend/](backend/) | `Shopping.Domain` ← `Shopping.Application` (חיפוש, כלים, קטלוג) ← `Shopping.Infrastructure` (EF Core, pgvector, תמונות) ← `Shopping.Api`; `Shopping.CatalogTool`; בדיקות Unit ו־Integration |
| [ai-service/](ai-service/) | FastAPI: `app/chat` (אורקסטרציה, חוזה, grounding, ביקורת), `app/providers` (Anthropic, Gemini, Fake), `app/indexing`, `evals/`, `tests/` |
| [deploy/gcp/](deploy/gcp/) | הקמה, seed, migration, deploy, verify, promote |
| [scripts/](scripts/) | הרצה מוגנת, dotnet בקונטיינר, smoke, כלי קטלוג |
| [docs/](docs/) | המסמכים (רשימה בסוף) |

---

## הרצה מקומית

דרישות: Docker Desktop, ‏Node.js 24 LTS, ‏Python 3.13 + [uv](https://docs.astral.sh/uv/). ‏.NET SDK 10 אופציונלי
(הסקריפטים מריצים אותו בקונטיינר).

```powershell
./scripts/init-env.ps1            # creates .env with random local secrets (never committed)
# in .env: AI_PROVIDER=gemini + GEMINI_API_KEY1, or AI_PROVIDER=fake (offline, tests only)
# for Claude: LLM_PROVIDER=anthropic + ANTHROPIC_API_KEY (scripts/set-anthropic-key.ps1)
docker compose up -d --build      # postgres + api (http://localhost:5080) + ai-service (internal only)
cd frontend; npm ci; npm start    # http://localhost:4200
./scripts/smoke.ps1               # end-to-end check of every hop
```

- ב־Development ה־migrations וקטלוג seed קטן רצים אוטומטית. הקטלוג המלא (R2.2) נטען דרך כלי הקטלוג ל־DB נפרד
  (`shopping_demo`). קבצי הקטלוג עצמם (`catalog-data/`) לא נמצאים ב־Git בגלל גודלם; חוזה הקטלוג והמחולל כן.
- **בלי מפתח AI** החנות עובדת אבל היועץ לא: `fake` מיועד לבדיקות בלבד, ואין נפילה שקטה אליו.
- התמונות כבויות מקומית כברירת מחדל (מוצג placeholder); בענן הן נחתמות בזהות השירות.

הוראות מלאות — קטלוג, אינדוקס סמנטי, הערכות, כל חבילות הבדיקה ומשתני הסביבה: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

---

## מגבלות ומה הייתי משפרת

**מגבלות בגרסה המוגשת**

- **אין חלופות מאומתות.** כשאין התאמה היועץ אומר זאת ושואל; הוא לא מציע מעצמו "כמעט מתאים" (למשל מעיל יוניסקס
  לבקשה של מעיל נשים).
- **צבעים לפי שמות הקטלוג.** "כחול" עשוי להחזיר גם תכלת וכחול נייבי.
- **לפעמים fallback במקום תשובה מלאה** — בכוונה, כשהתשובה לא עברה אימות. ההשוואה בין מוצרים בסיסית.
- **חשבונות ההדגמה משותפים**, ולכן ההיסטוריה שלהם גלויה לכל מי שמשתמש בהם.
- **Rate limit לפי IP ולפי instance** — הגנה מפני ניצול ועלות, לא מכסה גלובלית.
- **זמן תגובה** של 5–15 שניות לתור (כמה קריאות מודל ואימות); אין streaming.
- **Cloud SQL בחשבון ניסיון** בלי גיבוי מנוהל; הגיבויים הם dump לוגי שנשמר כתמונה פרטית.

**מה הייתי עושה בהמשך**

1. חלופות מבוקרות: ריכוך של תנאי אחד בכל פעם, עם הצגת הפער המדויק ("אין 38, יש 39").
2. מדידה חיה שיטתית של תיקוני הפרומפט, והחלפת חלק מעבודת המבקר בבדיקות דטרמיניסטיות מול הנתונים.
3. CI שמריץ את כל החבילות על כל commit, ו־streaming של התשובה.
4. מחיר יחסי ("משהו זול יותר"), מסנן מבצעים, עגלה ותשלום.
5. אינדקס ANN וניטור איכות החיפוש כשהקטלוג יגדל.

---

## מסמכים נוספים

| מסמך | תוכן |
|---|---|
| [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) | הרצה, בדיקות, הערכות, תצורה ומפתחות (באנגלית) |
| [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md) | Cloud Run, IAM, סודות, rollback ורשומת השחרור |
| [docs/AUTHENTICATION.md](docs/AUTHENTICATION.md) | sessions, CSRF, בעלות, key ring, חשבונות הדגמה |
| [docs/DATABASE.md](docs/DATABASE.md) | סכמה, אינדקסים, נעילות, צפייה ב־DB |
| [docs/ANGULAR_API_HANDOFF.md](docs/ANGULAR_API_HANDOFF.md) | חוזה ה־API הציבורי: שיחה, קטלוג, כניסה, היסטוריה |
| [docs/CATALOG_IMPORT.md](docs/CATALOG_IMPORT.md) · [docs/CATALOG_GENERATION_REVIEW.md](docs/CATALOG_GENERATION_REVIEW.md) | תהליך הקטלוג וחוזה הקטלוג |
| [docs/FINDINGS_STATUS.md](docs/FINDINGS_STATUS.md) | ממצאי הביקורת וההערכה: מה תוקן, מה נדחה ולמה |
| [docs/REGRESSION_SCENARIOS.md](docs/REGRESSION_SCENARIOS.md) | תרחישי רגרסיה |
| [docs/TESTING_GUIDE.md](docs/TESTING_GUIDE.md) | מדריך קצר לבודקים |
| [docs/UX_PRODUCT_POLISH.md](docs/UX_PRODUCT_POLISH.md) | סבב ה־UX |
| [docs/PROGRESS.md](docs/PROGRESS.md) | יומן החלטות ותוצאות לאורך הפיתוח (היסטורי; הקוד הוא מקור האמת) |

**שימוש בכלי AI בפיתוח:** Claude Code שימש כשותף לכתיבת קוד, בדיקות, ביקורות וסקריפטי פריסה. ההחלטות, ההיקף
והקבלה של כל שלב נשארו אצלי.
