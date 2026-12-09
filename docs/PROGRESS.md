# מסמך התקדמות — ELAD Shopping Assistant

מסמך האב הוא מסמך פרטי מקומי (`docs/ELAD_Shopping_Assistant_Architecture_v0.3.md`), שאינו חלק מהמאגר; הפניות § בקוד מתייחסות אליו.
מסמך זה מתעד מה מומש בפועל, אילו החלטות התקבלו ומה נבדק. הוראות הרצה: [README.md](../README.md).

| שלב | מצב | תאריך |
|---|---|---|
| Phase 1 — Walking Skeleton מקומי | הושלם ואושר | 2026-12-09 |
| Phase 1.1 — ניהול ספקי AI ומפתחות | הושלם | 2026-12-09 |
| Phase 2 — סכמת מסד הנתונים העסקית | הושלם, ממתין לאישור | 2026-12-09 |

---

## Phase 1 — Walking Skeleton

**מטרה:** להוכיח כל קפיצת תקשורת בקריאות אמיתיות, ללא מימוש הקטלוג, החיפוש או השיחה.

### מה הוכח בפועל

| קפיצה | הוכחה |
|---|---|
| Angular → .NET | ‏`smoke.ps1` דרך ה-proxy של `ng serve`; בדיקות Angular עם HttpTestingController |
| .NET ↔ PostgreSQL 17 + pgvector 1.0.0 | מיגרציה, seed, דירוג cosine אמיתי (Testcontainers) |
| .NET → Python | ‏`/api/skeleton/run`, `/api/system/status` עם service token |
| Python → Gemini | Function Calling ו-Embedding (`gemini-3.5-flash-lite`, `gemini-embedding-2`, 768 ממדים) |
| Python → כלי ב-.NET → PostgreSQL | ‏`lookup_test_sku` מחזיר מחיר ומלאי אמיתיים מה-DB; `nearest` מחזיר פריטים לפי pgvector |
| הגנות | נתיב פנימי ללא token מחזיר 401; Python אינו מפורסם ל-host; Production מסרב לעלות עם נתיבי אבחון או token סטטי |

הדגמה מלאה (Angular → .NET → Python → Gemini → כלי ב-.NET → PostgreSQL) החזירה עבור SKL-003 מחיר 349 ומלאי 3,
זהה לשליפה ישירה מה-DB, עם אותו CorrelationId בלוגים של כל השירותים.

### החלטות מרכזיות

| החלטה | סיבה |
|---|---|
| .NET 10 LTS, EF Core 10, Npgsql 10, Pgvector.EF 0.3.0 | LTS; השילוב נבדק מול DB אמיתי |
| Angular 21 (LTS), Node 24, TypeScript 5.9 | Angular 21 אינו תומך ב-TS 6 ומעלה |
| Python 3.13, FastAPI, Pydantic 2, google-genai | לפי מסמך האב |
| הרצת `dotnet run/test/ef` בקונטיינר (`scripts/dotnet.ps1`) | ‏Smart App Control חוסם DLL מקומיים לא חתומים |
| ‏`@rollup/wasm-node` דרך `overrides` | אותה סיבה, עבור הבינארי של Rollup |
| ‏`scripts/run-guarded.ps1` לכל הרצה כבדה | המחשב קפא בעבר מעומס זיכרון; timeout קשיח, סף זיכרון, ניקוי קונטיינרים של הפרויקט בלבד |
| תעודות CA מקומיות רק עם `INCLUDE_LOCAL_CA=true` (Compose בלבד) | אימות TLS לעולם אינו מבוטל; build ברירת מחדל דחה את ה-CA המקומי (`UnknownIssuer`) |
| CorrelationId בלוגים של .NET ו-Python | מסמך האב §1168; ללא תוכן שיחה בלוגים |

---

## Phase 1.1 — ניהול ספקי AI ומפתחות

### החלטות

1. **‏`AI_PROVIDER` מפורש וחובה** (`gemini` | `fake`). אין ברירת מחדל, ואין מצב `auto`.
   - ‏`gemini` ללא `GEMINI_API_KEY1` נכשל כבר בעלייה.
   - Gemini שנכשל מחזיר קוד שגיאה ולעולם אינו נענה ע"י Fake.
   - Fake מיועד לבדיקות ולהרצה מקומית כשנבחר במפורש.
2. **חמישה מפתחות, לפי סדר עדיפות** (`GEMINI_API_KEY1`…`5`, כל אחד מפרויקט Google Cloud נפרד).
   - מעבר למפתח הבא רק כשמפתח/פרויקט **נדחה**: ‏401, 403, או 400 עם מפתח לא תקין.
   - מפתח שנדחה מדולג למשך 10 דקות.
3. **מכסה (429) אינה נעקפת.**
   - ‏429 לעולם אינו גורם למעבר מפתח.
   - ניסיון חוזר באותו מפתח רק אם Google מסר זמן המתנה שנכנס בתקציב; אחרת `quota_exceeded`.
4. **Retry מוגבל לתקלות זמניות בלבד** (408, 5xx, רשת):
   - Exponential Backoff של 0.5 → 1 → 2 שניות, עם תקרה של 4 ועם jitter.
   - עד 3 ניסיונות ותקציב כולל של 20 שניות.
   - ללא מעבר מפתח, כי תקלה כזו היא אצל הספק ולא במפתח.
5. **ללא Retry:** בקשה לא תקינה (4xx אחר), כשל אימות TLS, ושגיאה לא צפויה.
6. **ריכוז בשכבת ה-Provider:** ‏`ai-service/app/providers/gemini_keys.py`.
   - ה-Orchestrator רואה רק תוצאה או `ProviderError` עם קוד ניטרלי: `auth_failed`, `quota_exceeded`, `unavailable`, `bad_request`, `invalid_response`.
   - ה-Retry הפנימי של ה-SDK כובה, כדי שהניסיונות לא יוכפלו.
7. **לוגים:**
   - כל קריאה מתועדת עם המפתח הלוגי (`key=key2`), מספר הניסיון, סוג הכשל וה-CorrelationId.
   - ערך המפתח לעולם אינו נרשם.
   - שגיאות תצורה אינן מדפיסות ערכים (`hide_input_in_errors`).
8. **הרחבה לספקים נוספים:** מימוש ה-Protocols ב-`providers/base.py`, ורישום ב-`providers/factory.py` וב-`AiProviderName`. אין שינוי בלוגיקה העסקית.

### תוצאות בפועל

| בדיקה | תוצאה |
|---|---|
| Python, כולל 26 בדיקות חדשות | 45 עברו; 2 ה-live מורצות בנפרד |
| Gemini אמיתי (`-m gemini`) | 3/3: Function Calling, Embedding, ו-**Failover אמיתי** (מפתח ראשי לא תקין, מעבר ל-key2) |
| .NET | 19 יחידה + 13 אינטגרציה = 32/32 |
| ‏`smoke.ps1` מול ה-stack עם 5 המפתחות | 13/13 |
| כל 5 המפתחות לא תקינים (מקצה לקצה) | key1 עד key5 נדחו (401); Python החזיר `llm_auth_failed`; ‏.NET רשם את הקוד והחזיר ללקוח 503 `ai_service_unavailable`; **אין תשובת Fake** |

**ממצא:** למפתחות בפורמט `AQ.` ‏Google מחזיר `401 UNAUTHENTICATED`, ולא `400 API_KEY_INVALID` כמו במפתחות הישנים. שני המקרים מסווגים כ"מפתח נדחה".

**תיקון נלווה:** קוד השגיאה הציבורי `ai-service_unavailable` אוחד ל-`ai_service_unavailable`, ב-snake_case כמו שאר הקודים.

### מגבלות ידועות (לכיול בהמשך)

- **זמן כולל לבקשה:**
  - המקרה הגרוע לפעולה בודדת הוא כ-35 שניות (תקציב של 20 שניות ועוד ניסיון אחרון של 15).
  - ריצה יכולה לכלול עד 3 קריאות LLM ו-Embedding אחד, וה-timeout של .NET הוא 60 שניות.
  - בתרחיש קיצוני .NET יחזיר 503, שהוא שגיאה מפורשת ולא תשובה ריקה.
  - תקציב זמן לבקשה שלמה מתוכנן לפי מסמך האב (§678).
- **מעבר מפתח באמצע שיחה:** כל ההיסטוריה נשלחת מחדש בכל קריאה. לא נבדק אם thought signatures של Gemini תקפות בין פרויקטים; המעבר נדיר, כי הוא קורה רק כשמפתח נדחה.
- **מצב המפתחות** (מפתח שנדחה) נשמר בזיכרון התהליך בלבד, ומתאפס בהפעלה מחדש.

---

## Phase 2 — מסד הנתונים העסקי ויסודות הקטלוג

**מטרה:** סכמת קטלוג אמיתית שאוכפת את כללי העסק, Registry של מאפיינים דינמיים ומסמכי חיפוש נגזרים.
לא כולל כלים ל-LLM, חיפוש או שיחה (Phase 3 ואילך).
פירוט מלא: [DATABASE.md](DATABASE.md) (סכמה, ERD, אכיפה, אינדקסים) ו-[CATALOG_IMPORT.md](CATALOG_IMPORT.md).

### מה מומש

- **10 טבלאות:** ‏`categories`, `products`, `product_categories`, `product_variants`, `colors`, `sizes`, `product_images`,
  `attribute_definitions`, `category_attributes`, `product_search_documents`.
  - שש הטבלאות של משתמשים ושיחה מתועדות בלבד.
  - המיגרציה היא `20261209130705_CatalogSchema`. היא מוסיפה טבלאות בלבד, ו-`skeleton_items` נשאר עד Phase 3.
- **Domain:** ישויות עם אינווריאנטים; ‏`CategoryTree` (ירושה, נראות, מניעת מעגלים); ‏`AttributeValidator`; ‏`ProductImageSelection`; ‏`ProductSearchDocument`.
- **Application:**
  - `ProductService`, `CategoryService`, `AttributeRegistryService`, `SearchDocumentService`, `CatalogImportService`.
  - כל כתיבה רצה בטרנזקציה אחת עם נעילת advisory של הקטלוג.
- **Infrastructure:**
  - קונפיגורציות EF עם 36 CHECK, ‏12 FK ו-25 אינדקסים מפורשים, בשמות snake_case.
  - `CatalogQueries`: ‏CTE רקורסיבי עם `CYCLE`, שאילתת SKU-first, ו-cosine מדויק.
- **Seed פיתוח:**
  - 8 מוצרים, 12 קטגוריות, 11 מאפיינים, 19 SKU.
  - כולל מקרי קצה: מוצר לא פעיל, קטגוריה מכובה עם ילד פעיל, SKU לא פעיל, מוצר שכולו אזל, מבצע על SKU שאזל.
  - הוא אידמפוטנטי ונטען ב-Development בלבד.

### החלטות וסטיות ממסמך האב

| החלטה | סיבה |
|---|---|
| ‏`products.slug` ייחודי (תוספת) | מפתח טבעי לייבוא אידמפוטנטי ולהפניות יציבות |
| ‏`categories.allowed_size_systems text[]` (תוספת) | מגביל מערכות מידות לקטגוריה; ‏`NULL` = ירושה, `[]` = ללא מידות |
| ‏`allowed_values` = מערך `{value, labelHe}` | קוד יציב למסננים, תווית עברית לתצוגה ולמסמך |
| וריאנטים: צורה אחידה, מערכת מידות אחת, צבע ומידה לא ניתנים לשינוי | שילוב (צבע, מידה) הוא זהות ה-SKU; שינוי שלו הוא SKU חדש |
| כללים בין שורות ב-Application (ולא triggers), תחת advisory lock | בדיקים, קריאים, ונותנים קוד שגיאה ברור; ה-DB אוכף כל מה שאפשר בשורה/אינדקס. פירוט המנגנון והמגבלות: DATABASE.md §7.1 |
| ‏RESTRICT על כל FK, ‏CASCADE רק למסמך החיפוש | מכבים ולא מוחקים; המסמך נגזר וניתן לבנייה מחדש |
| מחיר ומלאי אינם במסמך החיפוש | שינוי מחיר/מלאי אינו מחייב embedding מחדש |
| אין HNSW/IVFFlat, אין GIN על `attributes` עדיין | סריקה מדויקת מספיקה לקטלוג קטן; אינדקסים יתווספו לפי מדידה (§6.6) |
| כל המסמכים ב-seed הם `pending` | נקודות הקצה לאינדוקס והחיבור ל-Python נדחו ל-Phase 3; מחזור החיים נבדק בבדיקות |
| ‏`StartupGuards`: גם מיגרציות בעלייה וה-seed נחסמים מחוץ ל-Development | מסמך האב §6.6: לא לבצע Migration בכל cold start |
| ‏§22.1 במסמך האב (30–50 מוצרים וכלים ב-Phase 2) הוחלף | לפי הגדרת Phase 2 שאושרה: סכמה ויסודות בלבד |

### תוצאות בפועל

| בדיקה | תוצאה |
|---|---|
| ‏.NET יחידה | 88/88 |
| ‏.NET אינטגרציה (PostgreSQL 17 + pgvector אמיתי) | 101/101 (מתוכן 86 חדשות בקטלוג, כולל 4 בדיקות concurrency אמיתיות, ועוד 2 חדשות ב-DeploymentSafety) |
| בדיקות concurrency (‏3 הרצות חוזרות) | 4/4 בכל הרצה |
| Python | 48/48 (ללא שינוי קוד) |
| Angular | 7/7 + ‏`npm run build` תקין (ללא שינוי קוד) |
| ‏`smoke.ps1` מול ה-stack המלא עם Gemini אמיתי, אחרי המיגרציה | 12/12 |
| מיגרציה על ה-DB המקומי הקיים (volume של Phase 1) | הוחלה; 4 שורות `skeleton_items` נשמרו; seed יצר 8 מוצרים |
| הפעלה חוזרת של ה-API | ‏"No migrations were applied"; ‏seed: ‏0 נוצרו, 76 דולגו |
| סכמה פיזית (psql לקריאה בלבד) | 25 אינדקסים, 12 FK, 36 CHECK בקטלוג; ‏`CREATE TABLE` נדחה במצב read-only |

**ממצאים במהלך העבודה:**
- `pytest.exe` שנוצר ע"י uv נחסם ע"י Smart App Control. ‏`python -m pytest` עוקף זאת בלי לבטל את ההגנה.
- 3 תקלות שנמצאו בבדיקות עצמן ותוקנו:
  - המרת `InlineData` מ-int ל-`double?`
  - ‏cast חסר ל-`"char"` ב-SQL
  - תלות סדר בין שתי בדיקות

### לא נכלל (Phase 3)

- כלים ל-LLM (חיפוש, סינון, פרטי מוצר) ונקודות הקצה לאינדוקס.
- התאמת Python ל-`product_search_documents`.
- הסרת רכיבי ה-Skeleton.

---

## רכיבים זמניים (להסרה או החלפה ב-Phase 3)

- הטבלה `skeleton_items`, הישות `SkeletonItem` והמיגרציה `InitialSkeleton`.
- נתיבי `/api/skeleton/*`, `/internal/tools/skeleton/*` ו-`/internal/index/skeleton/*`.
- הכלי `lookup_test_sku`, ה-Orchestrator `skeleton_flow`, ודף האבחון ב-Angular.
- token סטטי בין השירותים: לפיתוח מקומי בלבד; בענן יוחלף ב-ID tokens של Google (מסמך האב §15.3).
