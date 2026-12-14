<div align="center">

# FORMA

**יועץ קניות בעברית, מעל חנות אופנה אמיתית**

שיחה חופשית בעברית, שמובילה למוצרים אמיתיים מהקטלוג: הצבע, המידה, המחיר והמלאי

<br>

**[לכניסה למערכת החיה ←](https://shopping-api-1026545748360.me-west1.run.app)**

<sub>חשבון הדגמה: <code>demo1@forma.example</code> / <code>FormaDemo1!</code> &nbsp;·&nbsp; <code>demo2@forma.example</code> / <code>FormaDemo2!</code></sub><br>
<sub>במסך הכניסה יש כרטיס שממלא את הפרטים בלחיצה. החשבונות משותפים לכל המבקרים — לא להזין מידע אישי.<br>הפנייה הראשונה אחרי זמן שקט לוקחת כמה שניות (Cloud Run מתעורר).</sub>

<br>

![Angular 21](https://img.shields.io/badge/Angular-21-DD0031) ![.NET 10](https://img.shields.io/badge/.NET-10-512BD4) ![Python FastAPI](https://img.shields.io/badge/Python-FastAPI-3776AB) ![PostgreSQL + pgvector](https://img.shields.io/badge/PostgreSQL-17%20%2B%20pgvector-336791) ![Google Cloud Run](https://img.shields.io/badge/Google%20Cloud-Run-4285F4)

</div>

<div dir="rtl">

## הפרויקט במבט אחד

| | |
|---|---|
| **חנות מלאה** | 291 מוצרים פעילים · כ־2,000 וריאנטים (SKU) · 725 תמונות · 51 קטגוריות |
| **יועץ שיחתי** | עברית חופשית, שאלות המשך, שינוי דרישות, השוואה, "אין התאמה" כנה |
| **מנוע חיפוש היברידי** | סינון SQL מדויק ברמת SKU, ודירוג סמנטי עם pgvector בתוך התוצאות |
| **שכבת אימות** | בדיקת הטקסט בקוד, בדיקה חיה של SKU ומחיר, מבקר, ותשובת fallback כשאין אימות |
| **ארכיטקטורה** | Angular ← ASP.NET Core (נתונים וכלים) ↔ Python FastAPI (AI), ‏PostgreSQL + pgvector |
| **חשבונות** | כניסה, sessions בצד השרת, CSRF, היסטוריית שיחות מופרדת לכל משתמש |
| **ענן** | Google Cloud Run, ‏Cloud SQL, ‏Cloud Storage, ‏Secret Manager, ‏Cloud Build |

</div>

![היועץ ממליץ על נעלי ספורט לבנות במידה 38 עד 300 ש״ח; ההמלצות מופיעות גם בחנות](docs/images/advisor-recommendations.png)

<div dir="rtl">

<sub>מהמערכת הפרוסה, עם הבקשה מתוך המטלה. כל כרטיס הוא SKU אחד (לבן, מידה 38) עם המחיר והמבצע מהמסד, וההמלצות מוצגות גם בראש החנות.</sub>

## הבעיה

בחנות מקוונת רגילה הלקוחה צריכה לדעת מה לחפש. אם היא רוצה "משהו נוח להליכה ליום עבודה ארוך, עד 300 ש״ח, לא
בשחור", היא צריכה לתרגם את זה בעצמה לקטגוריה, למסננים ולמידה, ואז לעבור על דפי מוצר כדי לבדוק אם המידה שלה
באמת קיימת בצבע שהיא רוצה.

מודל שפה פותר את החצי הראשון: הוא מבין בקשה אנושית. אבל במסחר זה לא מספיק. מודל שפה מנסח תשובה משכנעת גם כשאין
לו את הנתונים. הוא עלול להמציא מחיר, להגיד "במלאי" על מידה שאזלה, לבלבל בין צבעים של אותו מוצר, או להמליץ על מוצר
שלא קיים. דמיון סמנטי גם לא יודע לענות על השאלה "האם זה במידה 38 ומתחת ל־300". נעל שחורה במידה 37 יכולה להיות
"קרובה מאוד" ועדיין שגויה לגמרי.

**האתגר:** לחבר את ההבנה הגמישה של מודל שפה לעובדות המדויקות של מערכת מסחר — מחיר, מלאי, וריאנט ומאפיינים —
בלי לוותר על אף אחד מהשניים.

## הפתרון

FORMA מחלקת את העבודה בין שני סוגי רכיבים:

- **מודל השפה (הסתברותי)** אחראי להבנת הכוונה, לניהול השיחה ולניסוח. הוא מחליט מה לחפש, לא מה נכון.
- **שכבת התוכנה (דטרמיניסטית)** אחראית לנתונים, לאילוצים, להרשאות ולאימות. היא מסננת ב־SQL, בוחרת את ה־SKU, בונה
  את הכרטיסים ובודקת את הטקסט לפני שהוא מוצג.

המודל מבין את הבקשה וקורא לכלים ב־.NET, והשרת מתרגם את הבקשה לסכמת הקטלוג ומחפש. אחר כך המודל כותב טיוטה, והקוד
מאמת אותה מול הנתונים. כשתשובה לא עוברת אימות, היא מוחלפת בתשובה בטוחה שאומרת בכנות מה ידוע.

**הערך ללקוחה:** היא מתארת צורך במילים שלה ומקבלת מוצרים שבאמת קיימים בצבע ובמידה שלה, במחיר הנכון.
**הערך ההנדסי:** כל עובדה מסחרית נשענת על מקור אמת אחד. את ה־AI אפשר להחליף או לשפר בלי לגעת בנתונים, וכל רכיב
נבדק בנפרד.

## מסע קנייה לדוגמה

השיחה שבצילומים רצה על המערכת הפרוסה בבדיקת השחרור האוטומטית (`verify.ps1`, דפדפן Chromium אמיתי):

| הלקוחה כותבת | מה המערכת עושה |
|---|---|
| "נעלי ספורט לבנות במידה 38 עד 300 ש״ח" | המודל מפרש "לבנות" כצבע ואומר זאת במפורש (ומציע לחפש גם לבנות כקהל יעד). השרת מסנן נעלי ספורט, לבן, מידה 38, עד 300 ₪, במלאי, על אותו SKU. מוצגים שלושה כרטיסים, כולל מחיר מבצע (279.90 במקום 359.90). |
| "מה ההבדל בין הראשונה לשנייה?" | "הראשונה" ו"השנייה" מתפרשות מול הרשימה הפעילה שהשרת שמר, ולא מול זיכרון המודל. ההשוואה היא בחומר, בריפוד ובמבצע, עם הכרטיסים של שני ה־SKUs. |
| "מעיל במידה XXL עד 50 ש״ח" | אין התאמה. התשובה אומרת את זה עם התנאים שזוהו ושואלת אם להגדיל תקציב. היא לא ממציאה חלופה. החנות מסמנת שההמלצות שמוצגות הן מהבקשה הקודמת. |

ועוד שיחה מהבדיקה החיה שאחרי שחרור הייצוב, שבה התשובות הושוו לקטלוג:

| הלקוחה כותבת | מה המערכת עושה |
|---|---|
| "בעוד צבעים?" (על תיק גב שהוצג) | `get_products` מחזיר את כל ה־SKUs הפעילים של המוצר: שחור, כחול נייבי וחאקי, ב־209.90 ₪. |
| "בחאקי?" | מוצג כרטיס של וריאנט החאקי עצמו, עם המלאי שלו. |

</div>

<table>
<tr>
<td width="50%"><img src="docs/images/product-page.png" alt="דף מוצר: צבעים, מידות, מחיר מבצע, מידות שאזלו"></td>
<td width="50%"><img src="docs/images/follow-up-and-no-match.png" alt="שאלת השוואה על המוצרים שהוצגו, ובקשה שאין לה התאמה"></td>
</tr>
<tr>
<td dir="rtl"><sub>דף מוצר: וריאנטים של צבע ומידה ומחיר מבצע. מידות שאזלו אינן ניתנות לבחירה. "לשאול את היועץ על המוצר" פותח שיחה עם המוצר, הצבע והמידה שנבחרו.</sub></td>
<td dir="rtl"><sub>השוואה בין "הראשונה לשנייה" מול הרשימה הפעילה, ובקשה שאין לה התאמה: תשובה כנה, בלי מוצר ממוצא.</sub></td>
</tr>
</table>

<div dir="rtl">

## מה היועץ יודע לעשות

**הבנת הלקוחה**

- **בקשה חופשית ובקשה עקיפה.** "קר לי בבוקר בדרך לעבודה" היא בקשת קנייה. המודל מסיק סוגי מוצר ומחפש לפי משמעות.
- **חובה מול העדפה.** "עד 300", "מידה 38", "לא שחור" הם תנאים מחייבים. "נוח", "אלגנטי", "לטיול" הם העדפות שמשפיעות
  על הדירוג ולא מוחקות מוצרים.
- **דו־משמעות.** כשיש פרשנות סבירה, היועץ בוחר בה ואומר אותה במפורש ("קראתי 'לבנות' כצבע"). הוא שואל רק כשאין
  פרשנות סבירה.
- **מיפוי לסכמת הקטלוג.** מונחים בעברית ממופים לשדות ולמאפיינים של כל קטגוריה (חומר, עונה, עמידות למים, נפח),
  והשרת מוודא שהתנאי מופיע בטקסט של הלקוחה.
- **מחיר ומבצע.** מיון לפי מחיר, "רק במבצע", ו"משהו זול יותר" ביחס למוצר שהוצג.

**ניהול השיחה**

- **שינוי דרישות.** "בעצם עד 400", "גם בכחול", "בלי המידה": החיפוש הפעיל משתנה (`refine_search`) ושאר התנאים נשמרים.
- **הפניה למוצרים שהוצגו.** "הראשונה", "השנייה", "אותו תיק" מתפרשים מול הרשימה הפעילה ששמורה בשרת.
- **שאלות המשך על מוצר.** צבעים, מידות, מחיר ומלאי נשלפים מחדש מהמסד (`get_products`), ולא מהזיכרון.
- **השוואה** בין מוצרים שהוצגו.
- **אין התאמה או מידע חסר.** "לא מצאתי" עם התנאים שזוהו, או "אין לי מידע על זה" (למשל אחריות או ארץ ייצור), במקום
  ניחוש.

**חוויית המוצר**

- **מהשיחה לחנות ובחזרה.** ההמלצות מופיעות בשיחה ובראש החנות. לחיצה פותחת את דף המוצר בצבע ובמידה שהומלצו, ומדף
  מוצר אפשר לשאול את היועץ על המוצר.
- **חשבונות והיסטוריה.** "השיחות שלי" (פתיחה ומחיקה), שחזור אחרי רענון, ושיחה חדשה. כל משתמש רואה רק את השיחות שלו.
- **מובייל ונגישות.** RTL, יועץ במסך מלא בטלפון, ניווט מקלדת, ביטול בקשה באמצע.

## המטלה מול המימוש

| הדרישה במטלה | המימוש | מעבר לדרישה |
|---|---|---|
| עוזר קניות שעונה בעברית חופשית על סמך מלאי ומחירים אמיתיים בלבד | Tool Calling אמיתי מול כלים ב־.NET; הכרטיסים נבנים מהמסד; הערכים המסחריים בטקסט נבדקים מול הנתונים | שכבת אימות לפני פרסום: בדיקה חיה של SKU, מבקר, fallback דטרמיניסטי |
| התנהגות הגיונית כשאין מה להציע | fallback נפרד לכל מצב: אין התאמה, דרישה שלא אומתה, תקלה טכנית, בקשה לא ברורה | לא מוצגת חלופה כאילו היא עומדת בכל הדרישות |
| קטלוג קטן שנוצר לבד (מוצרים, צבעים, מידות, מלאי) | קטלוג R2.2: 291 מוצרים פעילים, כ־2,000 SKU, 725 תמונות, 51 קטגוריות | חוזה קטלוג, מחולל Registry, כלי import עם ולידציה, מאפיינים דינמיים לפי קטגוריה |
| ממשק Angular | Angular 21: חנות RTL מלאה, פאנל יועץ, כניסה, היסטוריה | מובייל, נגישות, שחזור אחרי רענון, ביטול |
| שירות AI ב־Python שמחובר ל־LLM ועובד עם נתונים אמיתיים | FastAPI: אורקסטרציה, Claude Sonnet (Gemini כגיבוי), Gemini Embeddings | אימות הטיוטה, ביקורת, תקציבים וזמני תפוגה לכל תור |
| Tools ב־.NET Core (C#) שהמודל משתמש בהם | `search_products`, `refine_search`, `get_products` (למודל) ו־`finalize` (לשכבת האימות) | נרמול כוונה מול Registry; הלוגיקה העסקית כולה ב־.NET |
| מסד נתונים SQL | PostgreSQL 17 + pgvector, ‏EF Core migrations | חיפוש מובנה וסמנטי באותו מסד, שאילתות פרמטריות בלבד |
| הרצה ב־GCP | Cloud Run (שני שירותים), Cloud SQL, Cloud Storage, Secret Manager, Cloud Build | פריסת candidate ללא תעבורה, בדיקות חיות מתוך Google, rollback מתועד |
| README: הבעיה, הרצה, החלטות, מה לא הושלם, מה הייתי משפרת | המסמך הזה, ועוד [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) | מסמכי ארכיטקטורה, אבטחה, פריסה וממצאים |
| קישור GitHub וקישור לאפליקציה בענן | הריפוזיטורי הזה והקישור למעלה | — |

## ארכיטקטורה

</div>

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

<div dir="rtl">

**למה כך:**

- **שלוש אחריויות, שלושה רכיבים.** Angular מדבר רק עם .NET. ‏.NET הוא הבעלים של הנתונים, של הלוגיקה העסקית ושל כל
  הכלים. Python הוא הבעלים של תהליך ה־AI ושל ספקי המודלים, ו**אינו ניגש למסד אף פעם**. מודל השפה לא מריץ SQL ולא
  רואה טבלאות; הוא יכול רק לבקש מכלים מוגדרים, והשרת מאמת את הקלט שלהם.
- **המסד הוא מקור האמת.** מחיר, מלאי, צבע ומידה נקראים מ־PostgreSQL בכל תור. הווקטור משמש רק לדירוג לפי משמעות,
  אף פעם לא כמקור לעובדה מסחרית.
- **שירות ה־AI פרטי.** רק ה־API יכול לקרוא לו, ורק הוא יכול לקרוא לכלים הפנימיים של ה־API (Google ID token עם
  audience וזהות קורא מאומתים). אין מפתחות service account.
- **החלפת ספק לא שוברת את המערכת.** החוזה של הכלים ניטרלי לספק, וההבדלים בין Claude ל־Gemini נשארים במתאם. החלפת
  ה־LLM לא משנה את מרחב ה־Embeddings ולא מחייבת אינדוקס מחדש.

### החלטות תכנון ופשרות (Trade-offs)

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

## מנוע החיפוש והבנת המשתמש

### מה קורה כשכותבים: "נעליים נוחות להליכה, מידה 38, עד 300 ש״ח, אבל לא בשחור"

</div>

```mermaid
flowchart TB
    Q["Customer message + server-side conversation state"] --> M1["1. LLM understands intent and calls a tool<br/>search_products / refine_search / get_products, strict schema"]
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

<div dir="rtl">

### למה חיפוש וקטורי לבד לא מספיק לחנות

1. **קודם סינון מדויק, אחר כך דירוג.** מחיר, מלאי, מידה, צבע, קטגוריה ומאפיינים מובנים הם תנאי SQL. הדמיון הסמנטי
   רק מסדר את מה שכבר עומד בכולם.
2. **הכל על אותו SKU.** "לבן במידה 38 במלאי" חייב להתקיים על וריאנט אחד — לא לבן במידה 40 ושחור במידה 38 של אותו
   מוצר. הכרטיס שמוצג הוא הוריאנט הזה.
3. **שאלות גלובליות לא נענות מ־Top-K.** "הכי זול" ו"כמה יש" מחושבים על כל הקבוצה הכשירה, לא על התוצאות הראשונות
   של החיפוש הסמנטי.
4. **חובה מול העדפה.** תנאי חובה מסננים; העדפות מדרגות. העדפה לא מוצגת כ"מאומתת" אם אין לה בסיס בנתונים.

### הרכיבים

| רכיב | מה הוא עושה | איפה |
|---|---|---|
| חוזה כלים קשיח | סכמה סגורה לכל כלי; ארגומנט לא חוקי נדחה עם קוד שגיאה, ולא "מתוקן" בשקט | [contract.py](ai-service/app/chat/contract.py) |
| Attribute Registry | מאפיינים דינמיים לפי קטגוריה, טיפוסים, אופרטורים וערכים מותרים | [CatalogSchema.cs](backend/Shopping.Application/Search/Structured/CatalogSchema.cs), [חוזה הקטלוג](docs/CATALOG_GENERATION_REVIEW.md) |
| נרמול כוונה | מיפוי מונחים לסכמה, `eq/neq/lt/lte/in/contains`, שלילה שלא מחזירה true על NULL, אימות ציטוט המקור | [IntentNormalizer.cs](backend/Shopping.Application/Search/Structured/IntentNormalizer.cs) |
| Intent Delta | שינוי דרישה על החיפוש הפעיל: החלפה, הרחבה ("גם בכחול") והסרה, בלי לאבד את שאר התנאים | [IntentDelta.cs](backend/Shopping.Application/Search/Structured/IntentDelta.cs) |
| חיפוש מובנה + סמנטי | SQL פרמטרי ברמת וריאנט, ומרחק קוסינוס של pgvector באותה שאילתה; מיון לפי מחיר, מבצע, מחיר יחסי | [StructuredSearchService.cs](backend/Shopping.Application/Search/Structured/StructuredSearchService.cs), [StructuredSearchQueries.cs](backend/Shopping.Infrastructure/Persistence/StructuredSearchQueries.cs) |
| מסמכי חיפוש | מסמך דטרמיניסטי אחד למוצר (שם, תיאור, מאפיינים) עם hash תוכן וגרסת בונה; וקטור שלא תואם למסמך נפסל | [SearchDocumentBuilder.cs](backend/Shopping.Application/Search/SearchDocumentBuilder.cs), [indexing](ai-service/app/indexing) |
| זכאות (Eligibility) | אותם כללים ב־SQL ובקוד, ונבדקים מול oracle עצמאי על הקטלוג האמיתי | [Eligibility.cs](backend/Shopping.Application/Search/Structured/Eligibility.cs) |
| רשימה פעילה | השרת קובע איזו רשימה מוצגת (`activeListMessageId`); "השנייה" מתפרשת מולה | [חוזה ה־API](docs/ANGULAR_API_HANDOFF.md) |
| שליפת מוצרים | `get_products` לשאלות על מוצר שהוצג, רק עם מזהה מהתור או מהרשימה הפעילה; מחזיר את כל ה־SKUs ומסמן איזה מהם הוצג | [GetProductsService.cs](backend/Shopping.Application/Search/Structured/GetProductsService.cs) |
| Finalize | בדיקה חיה של כל SKU מומלץ ושל כל ערך מוצג לפני הפרסום | [FinalizeService.cs](backend/Shopping.Application/Search/Structured/FinalizeService.cs) |
| אורקסטרציה | תור חסום: תקרת קריאות מודל וכלים, תקרת סבבים, deadline לתור; כל פעולה מקבלת את המינימום מהזמן שנשאר | [orchestrator.py](ai-service/app/chat/orchestrator.py) |
| אימות, ביקורת, fallback | ראו הסעיף הבא | [grounding.py](ai-service/app/chat/grounding.py), [audit.py](ai-service/app/chat/audit.py) |

האפיון המלא של המנוע הוא מסמך עבודה מקומי ולא פורסם בריפוזיטורי. הקוד מתועד ברמת הקובץ, וההחלטות והמדידות לאורך
הדרך נמצאות ב־[docs/PROGRESS.md](docs/PROGRESS.md).

## אמינות ואבטחה

### איך מצמצמים את הסיכון שמודל השפה ימציא

הפרומפט לבדו לא מספיק כדי למנוע ממודל להמציא עובדות, ולכן האחריות על העובדות עברה לקוד:

| הסיכון | המנגנון |
|---|---|
| מוצר שלא קיים | המודל יכול להמליץ רק על מוצר מתוצאת כלי **של אותו תור**; הפניה לא מוכרת נדחית. הכרטיסים נבנים בשרת, לא מהטקסט. |
| מחיר או מלאי שגויים | הטקסט כותב ערכים כ־placeholders שמתמלאים מהנתונים. מספר מסחרי חופשי (מחיר, "נשארו 2", אחוז הנחה, ספירה שלא תואמת) נחסם. `finalize` בודק חיה את ה־SKU, המלאי והמחיר. |
| ערך של מוצר אחר | כל ערך שייך למוצר של הפסקה שלו; ערך של מוצר אחר נחסם. |
| טענות היקף ו"לא נמצא" | מבקר בקריאת מודל נפרדת בודק את הטקסט שהמודל כתב: "רק", "אין בחנות", עובדה בלי כלי. |
| תשובה שלא ניתן לאמת | מוחקים רק את הפסקה הבעייתית אם השאר קוהרנטי; אחרת fallback דטרמיניסטי שאומר בכנות מה קרה. תקלה טכנית לא מוצגת כ"אין מוצרים". |
| Prompt Injection | המודל לא ניגש למסד ולא מריץ קוד; הכלים ברשימה סגורה עם סכמה קשיחה; מזהה מוצר שהומצא נדחה; בקשה "תמציא מחיר" נכשלת באימות. נבדק ב־[test_injection.py](ai-service/tests/test_injection.py) ובתורות חיות. |
| לולאות ועלות | תקרת סבבי כלים, תקרת קריאות מודל, deadline לתור, rate limit ב־API. |

**מה זה לא מבטיח:** המבקר עצמו הסתברותי, הבנת הכוונה תלויה במודל, ולא כל תיקוני הפרומפט נמדדו בריצה חיה.
המנגנונים מעדיפים "לא בטוח" על פני טעות, ולכן יש לזה מחיר: בהערכה החוזרת (after-G6, על `abc5a66`) שיעור
ה־fallback היה 34.6%, ו"לא מצאתי" שגוי היה אפס. אחרי תיקוני הייצוב השיעור לא נמדד מחדש. פירוט:
[docs/FINDINGS_STATUS.md](docs/FINDINGS_STATUS.md).

### אבטחה ופרטיות

- **כניסה:** ASP.NET Core Identity עם session בצד השרת. Cookie מסוג `__Host-`, ‏HttpOnly, ‏Secure, ‏SameSite=Strict.
  התנתקות מבטלת את ה־session, כך שעותק של ה־cookie כבר לא עובד.
- **CSRF:** אסימון anti-forgery על כל פעולה שמשנה מצב.
- **בעלות על שיחות:** בדיקת בעלים בכל נתיב; שיחה של משתמש אחר מחזירה 404. כניסה מפורשת פותחת חנות נקייה, ואחרי
  החלפת משתמש לא נשאר על המסך דבר מהמשתמש הקודם.
- **ניסיונות כניסה:** הודעת שגיאה כללית, נעילה והגבלת קצב. Rate limit לפי IP ולפי בעלי שיחה, כש־IP הלקוח נלקח
  מה־hop של Google ולא מכותרת שהלקוח שולט בה.
- **שירותים פנימיים:** שירות ה־AI פרטי; הכלים הפנימיים מקבלים רק את הזהות של `shopping-ai`. נתיבי אבחון חסומים
  מחוץ ל־Development, ו־`StartupGuards` מסרב לעלות ב־Production עם הגדרה מסוכנת.
- **סודות:** ב־Secret Manager בלבד; אין מפתחות service account; ה־key ring של Data Protection מוצפן בתעודה
  מ־Secret Manager; קובץ `.env` מקומי ולא ב־Git. משתמש ה־DB של האפליקציה מורשה רק לקריאה וכתיבה בטבלאות.
- **תמונות:** bucket פרטי, URL חתום ל־60 דקות.

פירוט: [docs/AUTHENTICATION.md](docs/AUTHENTICATION.md).

## מסד הנתונים והענן

### מודל הנתונים

</div>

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

<div dir="rtl">

- **מוצר מול וריאנט.** מוצר נושא שם, תיאור, קטגוריה ומאפיינים; וריאנט (SKU) נושא צבע, מידה, מחיר, מחיר מבצע ומלאי.
  ההמלצה היא תמיד על SKU, כי "יש במלאי" נכון רק לצבע ולמידה מסוימים.
- **מאפיינים דינמיים לפי קטגוריה** דרך Registry (חומר לחולצה, עמידות למים למעיל, נפח לתיק), עם טיפוסים ואופרטורים —
  בלי עמודה לכל מאפיין ובלי JSON חופשי שאי אפשר לסנן לפיו.
- **כתיבה לקטלוג** רק דרך שירותי ה־Application: טרנזקציה אחת ו־advisory lock; ה־import רק מוסיף ואידמפוטנטי.
- **הקטלוג (R2.2)** נוצר לצורך המטלה: 291 מוצרים פעילים, כ־2,000 SKU, 725 תמונות ב־Cloud Storage, 51 קטגוריות
  (ביגוד, הנעלה, תיקים, אקססוריז). מספר המוצרים, הקטגוריות והתמונות נבדק מול האתר החי בבדיקת השחרור.

פירוט הסכמה: [docs/DATABASE.md](docs/DATABASE.md) · תהליך הקטלוג: [docs/CATALOG_IMPORT.md](docs/CATALOG_IMPORT.md).

### ענן ופריסה

| רכיב | איך הוא בנוי |
|---|---|
| **Cloud Run** | `shopping-api` (ציבורי: .NET + Angular בקונטיינר אחד) ו־`shopping-ai` (פרטי), אזור `me-west1`, scale to zero |
| **Cloud Build** | `deploy.ps1` שולח `git archive HEAD`; הבנייה רצה בענן מה־commit עצמו, ו־tree מלוכלך נדחה. התמונה מתויגת ב־commit |
| **Cloud SQL** | PostgreSQL 17 + pgvector. Migrations רצות כצעד נפרד אחרי `pg_dump` מלא — לא בעליית השירות |
| **Cloud Storage** | תמונות מוצרים, bucket פרטי |
| **Secret Manager + IAM** | שלוש זהויות שירות (API, AI, Build) עם הרשאות מינימליות |
| **פריסה בטוחה** | revision חדש של ה־API עולה **בלי תעבורה** (tag `candidate`), נבדק, ורק אז `promote.ps1`. Rollback הוא הפניית התעבורה ל־revision הקודם |
| **בדיקות חיות** | `verify.ps1` רץ מתוך Google: health, כותרות אבטחה, נתיבים סגורים, כל הקטגוריות, כל דפי המוצר, כל התמונות החתומות, ודפדפן Chromium אמיתי (מחשב ומובייל) עם תורות יועץ |

**הגרסה הפרוסה:** קוד המוצר מ־commit `2c1466d` (revisions `shopping-api-00014-dof` / `shopping-ai-00012-27m`).
ה־commits שאחריו ב־`main` הם תיעוד בלבד. פירוט, טבלת ההרשאות ו־rollback: [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md).

## בדיקות

הבדיקות בשלוש שכבות, וההבחנה ביניהן חשובה: בדיקות דטרמיניסטיות מוכיחות שהקוד אוכף את הכללים, אבל לא שהמודל מבין
כל בקשה נכון. לשם כך יש הערכה חיה נפרדת.

**1. בדיקות אוטומטיות של הקוד**

| חבילה | מה היא בודקת |
|---|---|
| .NET Unit | נרמול כוונה, Intent Delta, זכאות, אופרטורים, חוזים |
| .NET Integration | PostgreSQL + pgvector אמיתי ב־Testcontainers (לא InMemory): כניסה, migrations, חוזים, שיחות, בעלות, חנות, הגנות פריסה, נעילת קטלוג |
| מנוע החיפוש על R2.2 | הקטלוג האמיתי מול oracle עצמאי: סטים מלאים, ספירות, אין התאמה בין SKUs שונים; וקטורי Gemini אמיתיים |
| Python | אימות הטיוטה, חסימת מספרים, הפניות, fallbacks, injection, חוזה הכלים, היקף הווריאנטים, ניהול מפתחות |
| Angular | רכיבי החנות והיועץ, מצב השיחה, שחזור, כניסה והחלפת משתמש |

**2. הערכה חיה של מנוע החיפוש.** סט תרחישים (כולל שאלת המטלה בשתי המשמעויות של "לבנות"), הערכה עצמאית בענף נפרד
וביקורת הנדסית חיצונית. ההכרעה האחרונה: **PASS WITH LIMITATIONS**. הממצאים והטיפול בהם:
[docs/FINDINGS_STATUS.md](docs/FINDINGS_STATUS.md) · תרחישי רגרסיה: [docs/REGRESSION_SCENARIOS.md](docs/REGRESSION_SCENARIOS.md).

**3. בדיקות השחרור (14.12.2026)**

| בדיקה | תוצאה |
|---|---|
| שחרור הכניסה וההיסטוריה: Angular build + unit | 89/89 |
| שחרור הכניסה וההיסטוריה: .NET unit | 271/271 |
| שחרור הכניסה וההיסטוריה: .NET integration (כניסה, migration, חוזים, שיחות, חנות, פריסה) | 104/104; אחרי תיקון forwarded-proto ‏66/66 |
| אבטחה חיה (גישה אנונימית, CSRF, קריאה/כתיבה/מחיקה בין משתמשים, ביטול cookie) | 24/24 |
| קטלוג חי | 291 מוצרים, 51 ספירות קטגוריה, 725/725 תמונות חתומות, bucket פרטי |
| 12 תורות יועץ חיות, כל כרטיס מול דף המוצר החי | עברו: סינון, צורך, תקציב, אין התאמה, שינוי תקציב, השוואה, סירוב להמציא מחיר, שיחה חדשה בלי דליפת הקשר |
| שחרור הייצוב: בדיקות רגרסיה לשני התיקונים | Python ‏`test_variant_scope` (9), ‏.NET ‏`SearchToolsApiTests` על PostgreSQL אמיתי (11), Angular ‏`auth.spec` (+2) |
| שחרור הייצוב: בדיקה חיה אחרי הקידום | צבעים ווריאנטים מול הקטלוג, אין התאמה, השוואה, "אין לי מידע", injection על מחיר, הפרדת חשבונות (404/401); ‏`verify.ps1` ‏**PASS** |

החבילה המלאה (‏459 בדיקות .NET ו־157 בדיקות חיפוש R2.2, ‏289 בדיקות Python) רצה על ענפי המקור לפני האינטגרציה; קוד
מנוע החיפוש לא שונה בשחרור הכניסה. אין CI אוטומטי — הבדיקות מורצות ידנית בסקריפטים המתועדים.

## מבנה הריפוזיטורי

| תיקייה | תפקיד |
|---|---|
| [frontend/](frontend/) | Angular 21: `store/` (בית, קטגוריה, מוצר), `advisor/` (פאנל, מצב השיחה), `core/api` (השער היחיד ל־HTTP), `core/auth`, `core/layout` |
| [backend/](backend/) | `Shopping.Domain` ← `Shopping.Application` (חיפוש, כלים, קטלוג, שיחות) ← `Shopping.Infrastructure` (EF Core, pgvector, תמונות) ← `Shopping.Api`; `Shopping.CatalogTool`; בדיקות Unit ו־Integration |
| [ai-service/](ai-service/) | FastAPI: `app/chat` (אורקסטרציה, חוזה, אימות, ביקורת), `app/providers` (Anthropic, Gemini, Fake), `app/indexing`, `evals/`, `tests/` |
| [deploy/gcp/](deploy/gcp/) | הקמה, seed, migration, deploy, verify, promote |
| [scripts/](scripts/) | הרצה מוגנת, dotnet בקונטיינר, smoke, כלי קטלוג |
| [docs/](docs/) | המסמכים (רשימה בסוף) |

## הרצה מקומית

דרישות: Docker Desktop, ‏Node.js 24 LTS, ‏Python 3.13 + [uv](https://docs.astral.sh/uv/). ‏.NET SDK 10 אופציונלי
(הסקריפטים מריצים אותו בקונטיינר).

</div>

```powershell
./scripts/init-env.ps1            # creates .env with random local secrets (never committed)
# in .env: AI_PROVIDER=gemini + GEMINI_API_KEY1, or AI_PROVIDER=fake (offline, tests only)
# for Claude: LLM_PROVIDER=anthropic + ANTHROPIC_API_KEY (scripts/set-anthropic-key.ps1)
docker compose up -d --build      # postgres + api (http://localhost:5080) + ai-service (internal only)
cd frontend; npm ci; npm start    # http://localhost:4200
./scripts/smoke.ps1               # end-to-end check of every hop
```

<div dir="rtl">

- ב־Development ה־migrations וקטלוג seed קטן רצים אוטומטית. הקטלוג המלא (R2.2) נטען דרך כלי הקטלוג ל־DB נפרד
  (`shopping_demo`). קבצי הקטלוג עצמם (`catalog-data/`) לא נמצאים ב־Git בגלל גודלם; חוזה הקטלוג והמחולל כן.
- **בלי מפתח AI** החנות עובדת אבל היועץ לא: `fake` מיועד לבדיקות בלבד, ואין נפילה שקטה אליו.
- התמונות כבויות מקומית כברירת מחדל (מוצג placeholder); בענן הן נחתמות בזהות השירות.

הוראות מלאות — קטלוג, אינדוקס סמנטי, הערכות, כל חבילות הבדיקה ומשתני הסביבה: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## מגבלות ומה הייתי משפרת

**מגבלות בגרסה המוגשת**

- **שיעור fallback גבוה.** כשהאימות לא עובר, הלקוחה מקבלת תשובה בטוחה וקצרה במקום תשובה מלאה (34.6% בהערכה
  after-G6; לא נמדד מחדש). למשל, "הכי זול" מחזיר את הכרטיס הנכון, אבל הטקסט יורד ל־fallback כי המבקר חוסם את
  הטענה.
- **אין חלופות מאומתות.** כשאין התאמה, היועץ אומר זאת ושואל. הוא לא מציע מעצמו "כמעט מתאים".
- **הבחירה בין המשך חיפוש לחיפוש חדש תלויה במודל.** לפעמים דרישה קודמת נשמרת או נשמטת בהמשך שיחה ארוכה. ניסוח
  מחדש או "שיחה חדשה" פותרים.
- **צבעים לפי שמות הקטלוג.** "כחול" עשוי להחזיר גם תכלת וכחול נייבי.
- **חשבונות ההדגמה משותפים**, ולכן ההיסטוריה שלהם גלויה לכל מי שמשתמש בהם.
- **Rate limit לפי IP ולפי instance** — הגנה מפני ניצול ועלות, לא מכסה גלובלית.
- **זמן תגובה** של 5–15 שניות לתור (כמה קריאות מודל ואימות); אין streaming.
- **Cloud SQL בחשבון ניסיון** בלי גיבוי מנוהל; הגיבויים הם dump לוגי שנשמר כתמונה פרטית.

**מה הייתי עושה בהמשך**

1. חלופות מבוקרות: ריכוך של תנאי אחד בכל פעם, עם הצגת הפער המדויק ("אין 38, יש 39").
2. להוריד את שיעור ה־fallback: להחליף חלק מעבודת המבקר בבדיקות דטרמיניסטיות (למשל "הכי זול" מול המיון בפועל),
   ולמדוד בריצה חיה שיטתית.
3. החלטה בקוד בין המשך חיפוש לחיפוש חדש, במקום להשאיר אותה למודל.
4. CI שמריץ את כל החבילות על כל commit, ו־streaming של התשובה.
5. עגלה ותשלום, ואינדקס ANN עם ניטור איכות חיפוש כשהקטלוג יגדל.

## תיעוד נוסף

| מסמך | תוכן |
|---|---|
| [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) | הרצה, בדיקות, הערכות, תצורה ומפתחות (באנגלית) |
| [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md) | Cloud Run, IAM, סודות, rollback ורשומות השחרור |
| [docs/AUTHENTICATION.md](docs/AUTHENTICATION.md) | sessions, CSRF, בעלות, key ring, חשבונות הדגמה |
| [docs/DATABASE.md](docs/DATABASE.md) | סכמה, אינדקסים, נעילות, צפייה ב־DB |
| [docs/ANGULAR_API_HANDOFF.md](docs/ANGULAR_API_HANDOFF.md) | חוזה ה־API הציבורי: שיחה, קטלוג, כניסה, היסטוריה |
| [docs/CATALOG_IMPORT.md](docs/CATALOG_IMPORT.md) · [docs/CATALOG_GENERATION_REVIEW.md](docs/CATALOG_GENERATION_REVIEW.md) | תהליך הקטלוג וחוזה הקטלוג |
| [docs/FINDINGS_STATUS.md](docs/FINDINGS_STATUS.md) | ממצאי הביקורת, ההערכה והייצוב: מה תוקן, מה נדחה ולמה |
| [docs/REGRESSION_SCENARIOS.md](docs/REGRESSION_SCENARIOS.md) | תרחישי רגרסיה |
| [docs/TESTING_GUIDE.md](docs/TESTING_GUIDE.md) | מדריך קצר לבודקים |
| [docs/UX_PRODUCT_POLISH.md](docs/UX_PRODUCT_POLISH.md) | סבב ה־UX |
| [docs/PROGRESS.md](docs/PROGRESS.md) | יומן החלטות ותוצאות לאורך הפיתוח (היסטורי; הקוד הוא מקור האמת) |

**שימוש בכלי AI בפיתוח:** Claude Code שימש כשותף לכתיבת קוד, בדיקות, ביקורות וסקריפטי פריסה. ההחלטות, ההיקף
והקבלה של כל שלב נשארו אצלי.

</div>
