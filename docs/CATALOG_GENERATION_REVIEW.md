# חוזה נתונים לקטלוג ההדגמה — גרסה 2.1 (לביקורת)

> מסמך תכנון. לא שונו קוד, סכמה, נתונים או משאבי ענן. לא נוצר קטלוג, לא נוצרו תמונות ולא נכתב פרומפט למודל החיצוני.
> המסמך מחליף את גרסה 1 (ביקורת התכנון), ומשלב את ההחלטות שאושרו. אחרי אישורו הוא יהיה המקור היחיד:
> - לפרומפט של ה-LLM החיצוני.
> - לקובץ ה-registry.
> - לוולידטור.
> - לצנרת התמונות.
>
> **מקור האמת לכללי הקוד:** הענף `main` (‏`v0.2-catalog-schema`). כל הפניה לקוד היא `קובץ:שורה`.

**מקרא סטטוס:**

| סימון | משמעות |
|---|---|
| ✅ **Verified** | נתמך היום, ונבדק בקוד ובבדיקות |
| 🟡 **Unverified** | נתמך לפי הקוד, אך לא נבדק בתרחיש הזה |
| 🔧 **Requires implementation** | דורש שינוי קוד או סכמה לפני השימוש (§20) |
| 💡 **Optional** | שיפור עתידי, לא חוסם |

**מה השתנה מגרסה 1:**
- מידות ילדים: `kids_age` (טווחי גיל) הוחלף ב-`kids_eu` (מידות מסחריות לפי גובה בס"מ).
- יחידות: קודים קנוניים (`cm`, `l`, `g`, `in`) עם תצוגה בעברית.
- ה-registry: נוספו 3 מאפיינים (`neckline`, `sheer`, `card_slots`) וערכים חדשים (`elbow`, `metal`, `events`). לכל מאפיין יש עכשיו תיאור, שמות נרדפים, טווח וסוג (עובדה, סולם מוגדר או סיווג).
- `modest` מוגדר עכשיו בקריטריונים אובייקטיביים.
- 16 מותגים, עם רמת מחיר ושיוך קבוע לקטגוריות.
- התמונות מיוצרות בשלבים. תמונות הצבע מתווספות אחרי הייבוא, בפורמט נפרד.
- קטלוג כללים מלא לוולידטור (§15), עם מזהים וחומרה.
- `boots` הפך לצומת ביניים (`fashion-boots` + `hiking-boots`), כדי שכל קטגוריה ראשית של מוצר תהיה עלה.
- קוד הסנדלים ב-SKU שונה ל-`SDL`, כדי לא להתבלבל עם קוד הצבע `SND` (חול).

**מה השתנה בגרסה 2.1** (החלטות 14–19 ב-§1):
- קטגוריות נוספות אינן מוגבלות לקולקציות. מותר לשייך מוצר גם לקטגוריית מוצר נוספת כשזה הגיוני עסקית (§3.1). המאפיינים עדיין נקבעים לפי הקטגוריה הראשית בלבד.
- מותג לא מוכר = שגיאה. חריגה מתחום ההתמחות הרגיל של מותג מוכר = אזהרה (B-06).
- `modest` הוא תגית סגנון של הקטלוג, ולא קביעה הלכתית (§6.3).
- כלל תצוגה: לא מציגים תמונה של צבע שונה מהצבע המבוקש (§14.6).
- המיפוי בין גיל לגובה ב-`kids_eu` הוא הערכה, ולא עובדה (§8).

---

## 1. רשומת החלטות

| # | החלטה | פירוט במסמך |
|---|---|---|
| 1 | 300 מוצרים, כ-2,000 SKUs, כ-750 תמונות | §4 |
| 2 | `target_audience` הוא `enum_list` חובה. אין מחלקות בעץ הקטגוריות | §3, §6 |
| 3 | 16 מותגים סינתטיים בעלי זהות מסחרית עקבית, כערכי enum במאפיין `brand` | §5 |
| 4 | מידות ילדים מסחריות: `kids_eu` לפי גובה, ומיפוי גיל מתועד | §8 |
| 5 | מסד הדגמה נפרד, פקודת ייבוא חיצונית, וולידטור שאוסף את כל השגיאות | §15, §16 |
| 6 | יחידות בקודים קנוניים, עם תצוגה בעברית | §9 |
| 7 | "מבצע" מחושב מהמחיר הרגיל מול המחיר האפקטיבי. אין קטגוריית מבצעים | §10 |
| 8 | registry עשיר בלי צמצום מלאכותי (39 מאפיינים) | §6 |
| 9 | תמונות 4:5, ‏1200×1500, ‏WebP, מוצר בלבד | §14 |
| 10 | מערך ביצועים של 12,000 מוצרים, אחרי Phase 3 | §19 |
| 11 | `modest`: משמעות מוגדרת, והפרדה בין עובדה לתיאור סובייקטיבי | §6.3 |
| 12 | מוסכמות SKU ו-storageKey עקביות וייחודיות | §11 |
| 13 | תמונות בשלבים: 10 ניסיון ← 300 ראשיות ← תמונות צבע | §14.1 |
| 14 | קוד מחלקה **U** נפרד לביגוד יוניסקס למבוגרים | §11.2 |
| 15 | `modest` לפי הקריטריונים העובדתיים, כתגית סגנון של הקטלוג ולא כקביעה הלכתית | §6.3 |
| 16 | בייבוא הראשוני רק התמונה הראשית; תמונות הצבע מתווספות אחר כך דרך השירות הקיים. אסור להציג תמונה של צבע שונה מהצבע המבוקש | §14.5, §14.6 |
| 17 | קטגוריות נוספות: גם קטגוריות מוצר, כשהשיוך הגיוני עסקית. המאפיינים נקבעים לפי הקטגוריה הראשית בלבד | §3.1 |
| 18 | מותג לא מוכר = שגיאה; חריגה מתחום ההתמחות של מותג מוכר = אזהרה | §5, B-06 |
| 19 | `kids_eu` מאושר; המיפוי בין גיל לגובה הוא הערכה, לא עובדה | §8 |

---

## 2. מי מייצר מה, ובאילו קבצים

| קובץ | מי מייצר | תוכן | יעד |
|---|---|---|---|
| `catalog-registry.json` | **סקריפט דטרמיניסטי מתוך המסמך הזה**, לא LLM | צבעים, מידות, 39 הגדרות מאפיינים, 53 קטגוריות; `products: []` | ייבוא ראשון, פעם אחת |
| `catalog-products-{batch}.json` | LLM חיצוני, לפי פרומפט (ייכתב אחרי האישור) | מוצרים בלבד; מערכי ה-registry ריקים | ייבוא, כל קובץ בטרנזקציה |
| `image-briefs-{batch}.json` | אותו LLM, באותה הרצה | תיאור חזותי לכל מוצר (§14.4) | קלט לצנרת התמונות |
| `images_manifest.json` | סקריפט דטרמיניסטי: קטלוג + briefs + מילון צבעים | כל 750 התמונות המתוכננות | צנרת התמונות |
| `images_state.json` | צנרת התמונות | מצב כל תמונה | צנרת התמונות |
| `image-attachments.json` | סקריפט דטרמיניסטי מתוך ה-manifest | תמונות הצבע שאושרו | פקודת `attach-images` |
| `coverage-fixtures.json` | המסמך הזה (§17) | טענות כיסוי שהוולידטור בודק | הוולידטור |

**עקרונות:**
- ה-LLM **אינו** ממציא registry. הוא מקבל אותו כרשימה סגורה ומייצר רק מוצרים.
- כל קובץ שנוצר ע"י LLM עובר ולידציה מלאה (§15) לפני כל ייבוא.
- הקבצים נשמרים מחוץ למאגר הקוד, או בתיקייה ייעודית שתוחלט בשלב המימוש. הם אינם חלק מה-build.

---

## 3. היררכיית הקטגוריות המלאה

**כללים:**
- העץ מחולק **לפי סוג מוצר**. קהל היעד הוא מאפיין (`target_audience`), והמחלקות ב-UI הן מסננים מעליו.
- **קטגוריה ראשית של מוצר חייבת להיות עלה עם קוד SKU** (עמודה "קוד"). צמתי ביניים ושורשים משמשים לירושה ולחיפוש צאצאים בלבד.
- `allowedSizeSystems` מוגדר בשורשים. כל השאר `null`, כלומר יורשים.
- **שיוכי המאפיינים:** ‏`displayOrder` של כל שיוך שווה לעמודת `order` ב-registry (§6.1). \* = `isRequired: true`.
- **מאפייני השורשים:**
  - `clothing`: ‏brand\*, target_audience\*, material\*, fit, pattern, style, season, intended_use, fabric_weight, stretch, care_instructions.
  - `footwear`: ‏brand\*, target_audience\*, material\*, closure_type, sole_material, cushioning, outsole_grip, shoe_width, breathable, waterproof, water_resistant, heel_height_cm, weight_g, style, season, intended_use, care_instructions.
  - `bags`: ‏brand\*, target_audience\*, material\*, pattern, style, intended_use, closure_type, compartments, waterproof, water_resistant, adjustable_straps, height_cm, width_cm, depth_cm, weight_g, care_instructions.
  - `accessories`: ‏brand\*, target_audience\*, material\*, pattern, style, season, care_instructions.
- **`descriptionHe`** של כל הקטגוריות הוא `null`. שם הקטגוריה נכנס למסמך החיפוש (`SearchDocumentBuilder.cs:31`), והתיאור אינו נכנס.

| # | slug | nameHe | הורה | displayOrder | עלה | קוד | מערכות מידות | שיוכים נוספים (מעבר להורים) |
|---|---|---|---|---:|:---:|---|---|---|
| 1 | `clothing` | ביגוד | — | 10 | | | `clothing_alpha`, `clothing_eu`, `kids_eu` 🔧 | ראו מאפייני השורשים |
| 2 | `tops` | חולצות וטופים | clothing | 10 | | | ↑ | sleeve_length, neckline, sheer |
| 3 | `t-shirts` | טישרטים | tops | 10 | ✔ | TSH | ↑ | — |
| 4 | `shirts-blouses` | חולצות מכופתרות ובלוזות | tops | 20 | ✔ | SHR | ↑ | — |
| 5 | `knitwear` | סריגים וסוודרים | tops | 30 | ✔ | KNT | ↑ | warmth_level |
| 6 | `sweatshirts` | סווטשירטים וקפוצ'ונים | tops | 40 | ✔ | SWT | ↑ | hood, warmth_level |
| 7 | `bottoms` | מכנסיים וחצאיות | clothing | 20 | | | ↑ | — |
| 8 | `jeans` | ג'ינסים | bottoms | 10 | ✔ | JNS | ↑ | — |
| 9 | `trousers` | מכנסיים ארוכים | bottoms | 20 | ✔ | TRS | ↑ | — |
| 10 | `shorts` | מכנסיים קצרים | bottoms | 30 | ✔ | SHO | ↑ | — |
| 11 | `skirts` | חצאיות | bottoms | 40 | ✔ | SKR | ↑ | garment_length, lining, sheer |
| 12 | `dresses` | שמלות | clothing | 30 | ✔ | DRS | ↑ | sleeve_length, neckline, sheer, garment_length, lining |
| 13 | `outerwear` | מעילים וז'קטים | clothing | 40 | | | ↑ | garment_length, warmth_level, hood, lining, waterproof, water_resistant, closure_type |
| 14 | `coats` | מעילים | outerwear | 10 | ✔ | COT | ↑ | — |
| 15 | `jackets` | ז'קטים | outerwear | 20 | ✔ | JKT | ↑ | — |
| 16 | `raincoats` | מעילי גשם | outerwear | 30 | ✔ | RNC | ↑ | — |
| 17 | `activewear` | בגדי ספורט | clothing | 50 | ✔ | ACT | ↑ | sleeve_length, breathable |
| 18 | `sleepwear` | פיג'מות ובגדי בית | clothing | 60 | ✔ | SLP | ↑ | sleeve_length |
| 19 | `footwear` | הנעלה | — | 20 | | | `footwear_eu` | ראו מאפייני השורשים |
| 20 | `sneakers` | נעלי ספורט וסניקרס | footwear | 10 | | | ↑ | — |
| 21 | `casual-sneakers` | סניקרס יומיומיות | sneakers | 10 | ✔ | SNK | ↑ | — |
| 22 | `running-shoes` | נעלי ריצה | sneakers | 20 | ✔ | RUN | ↑ | — |
| 23 | `training-shoes` | נעלי אימון | sneakers | 30 | ✔ | TRN | ↑ | — |
| 24 | `boots` | מגפיים ונעלי שטח | footwear | 20 | | | ↑ | — |
| 25 | `fashion-boots` | מגפיים ומגפונים | boots | 10 | ✔ | BOT | ↑ | — |
| 26 | `hiking-boots` | נעלי הליכה ושטח | boots | 20 | ✔ | HIK | ↑ | — |
| 27 | `sandals` | סנדלים | footwear | 30 | ✔ | SDL | ↑ | — |
| 28 | `slippers` | כפכפים ונעלי בית | footwear | 40 | ✔ | SLI | ↑ | — |
| 29 | `dress-shoes` | נעליים אלגנטיות | footwear | 50 | | | ↑ | — |
| 30 | `flats` | נעליים שטוחות ובלרינות | dress-shoes | 10 | ✔ | FLT | ↑ | — |
| 31 | `heels` | נעלי עקב | dress-shoes | 20 | ✔ | HEL | ↑ | — |
| 32 | `loafers-oxfords` | מוקסינים ואוקספורד | dress-shoes | 30 | ✔ | LOF | ↑ | — |
| 33 | `bags` | תיקים | — | 30 | | | `[]` | ראו מאפייני השורשים |
| 34 | `backpacks` | תיקי גב | bags | 10 | ✔ | BPK | ↑ | capacity_liters, laptop_compartment, max_laptop_inches |
| 35 | `handbags` | תיקי יד | bags | 20 | ✔ | HBG | ↑ | — |
| 36 | `crossbody-bags` | תיקי צד וכתף | bags | 30 | ✔ | CRB | ↑ | — |
| 37 | `tote-bags` | תיקי טוט | bags | 40 | ✔ | TOT | ↑ | — |
| 38 | `travel-bags` | תיקי נסיעה | bags | 50 | ✔ | TRV | ↑ | capacity_liters |
| 39 | `laptop-bags` | תיקי מחשב | bags | 60 | ✔ | LAP | ↑ | laptop_compartment, max_laptop_inches |
| 40 | `accessories` | אביזרי אופנה | — | 40 | | | `clothing_alpha` | ראו מאפייני השורשים |
| 41 | `hats` | כובעים | accessories | 10 | ✔ | HAT | ↑ | — |
| 42 | `scarves` | צעיפים | accessories | 20 | ✔ | SCF | ↑ | warmth_level, width_cm, length_cm |
| 43 | `belts` | חגורות | accessories | 30 | ✔ | BLT | ↑ | closure_type, width_cm, length_cm |
| 44 | `wallets` | ארנקים | accessories | 40 | ✔ | WLT | ↑ | closure_type, compartments, card_slots, height_cm, width_cm |
| 45 | `gloves` | כפפות | accessories | 50 | ✔ | GLV | ↑ | warmth_level |
| 46 | `sunglasses` | משקפי שמש | accessories | 60 | ✔ | SUN | ↑ | uv_protection |
| 47 | `collections` | קולקציות | — | 90 | | | `[]` | — |
| 48 | `back-to-school` | חזרה לבית הספר | collections | 10 | | | ↑ | — |
| 49 | `events` | חגים ואירועים | collections | 20 | | | ↑ | — |
| 50 | `travel` | טיולים ונסיעות | collections | 30 | | | ↑ | — |
| 51 | `winter-essentials` | חיוני לחורף | collections | 40 | | | ↑ | — |
| 52 | `archive` | ארכיון קולקציות (**`isActive: false`**) | collections | 90 | | | ↑ | — |
| 53 | `last-season` | העונה הקודמת (פעילה, מתחת להורה כבוי) | archive | 10 | | | ↑ | — |

**סיכום:** 53 קטגוריות, מהן 36 עלים ראשיים. כל הקטגוריות `isActive: true`, חוץ מ-`archive`.

**אימות מול הקוד:**
- ‏slug ייחודי גלובלית (`ux_categories_slug`), אין מעגלים (`CategoryTree.cs:79-82`). ✅
- ירושת מאפיינים לפי השרשרת של הקטגוריה הראשית בלבד (`AttributeInheritance.cs:12-48`). ✅
- אף מאפיין אינו משויך פעמיים באותה שרשרת. למשל `warmth_level` משויך ל-`knitwear` ול-`outerwear`, שהן שרשראות נפרדות. ✅
- "עלה בלבד" ו"לא קולקציה" **אינם נאכפים בקוד**, ולכן הם כללי ולידטור R-03 ו-R-04. 🔧

### 3.1 קטגוריות נוספות (`additionalCategorySlugs`)

**ההחלטה:** מוצר יכול להשתייך, מלבד הקטגוריה הראשית, גם ל:
- **קולקציות** (צאצאי `collections`).
- **קטגוריות מוצר נוספות**, כשהשיוך הגיוני עסקית.

**מה השיוך הנוסף משנה ומה לא:**

| היבט | השפעה | מקור |
|---|---|---|
| מאפיינים (שיוך, חובה, סדר) | **אין.** נקבעים לפי שרשרת הקטגוריה הראשית בלבד | `AttributeInheritance.cs:17` ✅ |
| מערכות מידות מותרות | **אין.** נבדקות מול הקטגוריה הראשית | `ProductService.cs:188-191` ✅ |
| קוד SKU (`D`, `TTT`) והספירה ב-§4 | **אין.** לפי הקטגוריה הראשית | §11.2 |
| חיפוש לפי קטגוריה וצאצאיה | המוצר מופיע גם תחת הקטגוריה הנוספת | `CatalogQueries.cs:81` ✅ |
| מסמך החיפוש | שם הקטגוריה הנוספת נכנס לשורה "קטגוריות נוספות", ולכן משפיע על ה-embedding | `SearchDocumentBuilder.cs:34-38` ✅ |

**מתי שיוך לקטגוריית מוצר נוספת הגיוני** (דוגמאות):

| מוצר (ראשית) | קטגוריה נוספת | נימוק |
|---|---|---|
| תיק גב עם תא למחשב (`backpacks`) | `laptop-bags` | משמש בפועל כתיק מחשב |
| ז'קט אטום למים (`jackets`) | `raincoats` | מתפקד כמעיל גשם |
| נעלי הליכה קלות (`hiking-boots`) | `casual-sneakers` | נלבשות גם ביומיום |
| תיק צד גדול (`crossbody-bags`) | `tote-bags` | ניתן לשאת כטוט |
| סנדל שטח (`sandals`) | — | שיוך ל-`hiking-boots` **אינו** הגיוני: סוג נעל שונה |

**כללים** (§15):
- **R-04 (שגיאה):**
  - הקטגוריה קיימת, ושונה מהראשית.
  - אין כפילויות.
  - קטגוריית מוצר נוספת חייבת להיות **עלה** עם קוד SKU, כמו קטגוריה ראשית.
  - שורשים וצמתי ביניים אסורים כקטגוריה נוספת: הם כבר מכילים את המוצר דרך הצאצאים, או שהשיוך רחב מדי.
- **R-09 (אזהרה):** קטגוריה נוספת שהיא אב או צאצא של הקטגוריה הראשית מיותרת.
- **B-21 (אזהרה):** קטגוריית מוצר נוספת **תחת שורש אחר** משורש הקטגוריה הראשית (למשל ביגוד תחת `footwear`). מותר רק כחריג מכוון ומסומן.
- **B-22 (אזהרה):** יותר משתי קטגוריות מוצר נוספות, או יותר מארבע קטגוריות נוספות בסך הכל.
- **C-13 (אזהרה):** 10–25 מוצרים עם קטגוריית מוצר נוספת. היעד הוא תמיכה בתרחישים, לא שיוך גורף.

---

## 4. חלוקה מדויקת של 300 המוצרים

### 4.1 ביגוד (185)

ספירת המחלקות לפי `target_audience`:
- **W** = ‏`["women"]`
- **M** = ‏`["men"]`
- **U** = יוניסקס מבוגרים, ‏`["women","men"]`. נספר בתוך עמודת גברים.
- **G** = ‏`["girls"]`
- **B** = ‏`["boys"]`

| עלה | נשים W | גברים M (מתוכם U) | בנות G | בנים B | סה"כ |
|---|---:|---:|---:|---:|---:|
| t-shirts | 8 | 10 (2) | 4 | 5 | 27 |
| shirts-blouses | 10 | 10 | 2 | 2 | 24 |
| knitwear | 6 | 4 | 1 | 1 | 12 |
| sweatshirts | 4 | 4 (2) | 3 | 3 | 14 |
| jeans | 6 | 6 | 2 | 3 | 17 |
| trousers | 5 | 5 | 2 | 2 | 14 |
| shorts | — | 5 | — | 2 | 7 |
| skirts | 8 | — | 2 | — | 10 |
| dresses | 12 | — | 4 | — | 16 |
| coats | 4 | 3 | 1 | 1 | 9 |
| jackets | 4 | 5 | 2 | 2 | 13 |
| raincoats | 2 | 2 (1) | — | 1 | 5 |
| activewear | 4 | 6 (2) | 1 | 2 | 13 |
| sleepwear | 2 | — | 1 | 1 | 4 |
| **סה"כ** | **75** | **60 (7)** | **25** | **25** | **185** |

### 4.2 הנעלה (65)

| עלה | W | M (מתוכם U) | G | B | סה"כ |
|---|---:|---:|---:|---:|---:|
| casual-sneakers | 6 | 5 (2) | 2 | 2 | 15 |
| running-shoes | 3 | 3 (1) | 1 | — | 7 |
| training-shoes | 2 | 2 | — | 1 | 5 |
| fashion-boots | 3 | 1 | 1 | — | 5 |
| hiking-boots | 2 | 2 (1) | — | 1 | 5 |
| sandals | 4 | 2 | 2 | 2 | 10 |
| slippers | 2 | 1 (1) | 1 | 1 | 5 |
| flats | 4 | — | 1 | — | 5 |
| heels | 4 | — | — | — | 4 |
| loafers-oxfords | — | 3 | — | 1 | 4 |
| **סה"כ** | **30** | **19 (5)** | **8** | **8** | **65** |

### 4.3 תיקים (30) ואביזרים (20)

**K** = ילדים יוניסקס, ‏`["girls","boys"]`. מותר רק במוצרים ללא מידה (B-04).

| עלה | W | M | U | G | B | K | סה"כ |
|---|---:|---:|---:|---:|---:|---:|---:|
| backpacks | 1 | 1 | 4 | — | — | 2 (ילקוטים) | 8 |
| handbags | 6 | — | — | — | — | — | 6 |
| crossbody-bags | 4 | — | 1 | — | — | — | 5 |
| tote-bags | 3 | — | 1 | — | — | — | 4 |
| travel-bags | — | — | 4 | — | — | — | 4 |
| laptop-bags | — | 1 | 2 | — | — | — | 3 |
| hats | 1 | 1 | 1 | — | — | 1 | 4 |
| scarves | 2 | — | 1 | — | — | — | 3 |
| belts | 2 | 2 | — | — | — | — | 4 |
| wallets | 1 | 2 | 1 | — | — | — | 4 |
| gloves | — | — | 1 | — | — | 1 | 2 |
| sunglasses | 1 | — | 2 | — | — | — | 3 |
| **סה"כ** | **21** | **7** | **18** | — | — | **4** | **50** |

### 4.4 סיכומים ויעדים נגזרים

| מדד | יעד | בדיקה |
|---|---|---|
| מוצרים | 300 בדיוק (185 + 65 + 50) | C-01, שגיאה |
| יוניסקס מבוגרים (U) | 7 + 5 + 18 = **30 (10%)** | C-02, שגיאה בספירה המדויקת |
| ילדים יוניסקס (K) | 4 | C-02 |
| מוצרים בקולקציה אחת לפחות | 45–60. ‏back-to-school ≥15, events ≥12, travel ≥12, winter-essentials ≥12, last-season ≥8 | C-08 |
| מוצרים בשתי קולקציות לפחות | ≥5 | C-08 |
| מוצרים לא פעילים (`isActive: false`) | 9 (3%) | C-06 |
| מוצרים פעילים שכל ה-SKUs שלהם אזלו | 9 (3%) | C-07 |
| מוצרים במבצע (SKU אחד לפחות עם `salePrice`) | 54–66 (כ-20%) | C-05 |

**הערכת SKUs** (יעד כולל 1,800–2,100, בדיקה C-10):

| קבוצה | מוצרים | צבעים למוצר | מידות לצבע | SKUs למוצר (ממוצע) | סה"כ |
|---|---:|---|---|---:|---:|
| ביגוד מבוגרים | 135 | 2–3 | 3–5 | 7 | 945 |
| ביגוד ילדים | 50 | 2 | 3–4 | 6 | 300 |
| הנעלה | 65 | 2 | 4–5 | 9 | 585 |
| תיקים | 30 | 2–3 | — | 2.5 | 75 |
| אביזרים | 20 | 1–3 | 0–4 | 2.5 | 50 |
| **סה"כ** | **300** | | | | **≈1,955** |

**הערכת תמונות:** 300 ראשיות + תמונה אחת לכל צבע נוסף (≈1.5 למוצר) ≈ **750**.

**לא חובה למלא את כל השילובים:** מטריצת צבע×מידה חלקית מותרת ומציאותית (`Product.cs:129-131`). ✅

---

## 5. מותגים

**מבנה:** ערכי enum במאפיין `brand`. ה-code באנגלית, ה-label בעברית. אין שינוי סכמה. ✅
- ⚠️ לפני השימוש יש לוודא ידנית שהשמות אינם מותגי אופנה קיימים בישראל (סיכון 6 ב-§21).
- **שפת העיצוב** (עמודה אחרונה) נכנסת ל-briefs של התמונות ולטון התיאורים. היא **לא** נכנסת לנתונים. אין לוגו בשום תמונה.

| code | labelHe | רמה | עלים מותרים | קהלים מותרים | שפת עיצוב | יעד מוצרים |
|---|---|---|---|---|---|---:|
| `northline` | נורת'ליין | mid | coats, jackets, raincoats, knitwear, sweatshirts, scarves, gloves | W, M, U | קווים נקיים בהשראה סקנדינבית, צבעים מושתקים, בדים עבים | 15–25 |
| `stride_lab` | סטרייד לאב | mid | casual-sneakers, running-shoes, training-shoes, activewear | W, M, U, G, B | סניקרס מינימליסטיות, לבן ונייטרלי, ללא הדפסים | 20–30 |
| `kalia` | קליה | mid | dresses, skirts, shirts-blouses, t-shirts, knitwear | W, G | נשי ורך, הדפסים עדינים, אורכי מידי | 18–28 |
| `sela_classic` | סלע קלאסיק | premium | shirts-blouses, trousers, knitwear, coats, jackets, loafers-oxfords, belts | M, B | מחויט וקלאסי, כותנה ופשתן, צבעי כחול-אפור | 15–25 |
| `keshet_kids` | קשת קידס | mid | כל עלי הביגוד חוץ מ-heels, וגם casual-sneakers, fashion-boots, sandals, slippers, flats, backpacks | G, B, K | צבעוני ושמח, עמיד לשימוש יומיומי | 25–35 |
| `little_oren` | ליטל אורן | value | t-shirts, sweatshirts, trousers, jeans, shorts, sleepwear, knitwear | G, B | בייסיק נוח מכותנה, צבעים רכים | 12–20 |
| `aravah_outdoor` | ערבה אאוטדור | premium | hiking-boots, sandals, raincoats, jackets, activewear, backpacks, travel-bags, hats | W, M, U, G, B | טכני ושטח, ירוקים וחומים, תפרים אטומים | 15–25 |
| `tavor_works` | תבור וורקס | mid | backpacks, laptop-bags, travel-bags, tote-bags, crossbody-bags | W, M, U, K | עירוני ופונקציונלי, ניילון וקנבס, הרבה כיסים | 12–18 |
| `gefen_leather` | גפן לת'ר | premium | handbags, crossbody-bags, tote-bags, wallets, belts, gloves | W, M, U | מוצרי עור קלאסיים, קוניאק, שחור וחום | 12–18 |
| `dune_walk` | דיון ווק | value | sandals, slippers, flats, casual-sneakers | W, M, U, G, B | קליל וקיצי, חומרים טבעיים | 12–20 |
| `noa_basics` | נועה בייסיקס | value | t-shirts, knitwear, sweatshirts, trousers, jeans, skirts, sleepwear, activewear | W | בסיס יומיומי פשוט ונוח | 15–25 |
| `harbor_lane` | הארבור ליין | mid | t-shirts, shirts-blouses, sweatshirts, knitwear, jeans, trousers, shorts, jackets | M, U, B | קז'ואל ימי, פסים, כחולים | 18–28 |
| `ofek_active` | אופק אקטיב | mid | activewear, training-shoes, running-shoes, sweatshirts, t-shirts, hats | W, M, U, G, B | ספורטיבי וטכני, בדים נושמים | 12–20 |
| `atelier_shir` | אטלייה שיר | premium | dresses, skirts, shirts-blouses, coats, heels, flats, handbags | W, G | ערב ואירועים, בדים מבריקים, גזרות מדויקות | 12–20 |
| `metro_step` | מטרו סטפ | mid | casual-sneakers, fashion-boots, loafers-oxfords, heels, flats | W, M, U | נעליים עירוניות, עור וזמש | 12–20 |
| `sahar_accessories` | סהר אקססוריז | value | hats, scarves, gloves, sunglasses, belts | W, M, U, K | אביזרים בצבעים עונתיים | 10–16 |

**כללים:**
- **מותג לא מוכר = שגיאה** (A-02): הערך חייב להיות אחד מ-16 הקודים. הקוד אוכף זאת כבר היום (`invalid_enum_value`). ✅
- **B-06 (אזהרה, לא חוסם):** חריגה מתחום ההתמחות הרגיל של מותג מוכר. כלומר:
  - העלה הראשי אינו ברשימת העלים של המותג, או
  - ערך ב-`target_audience` אינו בקהלים שלו.
  - U = ‏women+men; ‏K = ‏girls+boys.
  - החריגה מותרת, אך מדווחת, כדי לשמור על זהות מסחרית עקבית.
- **C-14 (אזהרה):** חריגות B-06 בכל הקטלוג ≤5% מהמוצרים (≤15).
- **C-03:** בכל מותג יש לפחות 8 מוצרים. ספירה מחוץ לטווח היעד היא אזהרה.
- **רמת המחיר** קובעת את רצועת המחיר (§10.1).
- כל תא בחלוקה של §4 מכוסה לפחות במותג אחד. למשל: נעלי בנים מסוג loafers נמכרות ב-`sela_classic`, וכפכפי U ב-`dune_walk`.
- **שאלת "אדידס"** מהמבחן: אין מותגים אמיתיים, ולכן התשובה היא "אין התאמה" מכובדת עם חלופות (§17, F03).

---

## 6. Attribute Registry (39 מאפיינים)

### 6.1 טבלת המאפיינים

**עמודות:**
- **אופי:** 
  - **עובדה** = נתון מדיד או אובייקטיבי.
  - **סולם** = דרגה עם הגדרה מפורשת (§6.2).
  - **סיווג** = שיפוט סובייקטיבי, מוגבל במספר ערכים.
- **F** = ‏`isFilterable`, ‏**S** = ‏`isSearchable`.
- **טווח:** נאכף בוולידטור (A-07) 🔧. הקוד אינו בודק טווחים (`AttributeValidator.cs:71-76`).

| # | key | labelHe | type | ערכים (code=label) / יחידה | טווח | אופי | F | S | שיוך (\*=חובה) | order |
|---|---|---|---|---|---|---|---|---|---|---:|
| 1 | `brand` | מותג | enum | 16 ערכים, §5 | — | עובדה | ✔ | ✔ | 4 שורשי המוצרים\* | 1 |
| 2 | `target_audience` | מיועד ל | enum_list | women=נשים, men=גברים, girls=בנות, boys=בנים | 1–2 ערכים | עובדה | ✔ | ✔ | 4 השורשים\* | 2 |
| 3 | `material` | חומר | enum | cotton=כותנה, linen=פשתן, wool=צמר, viscose=ויסקוזה, polyester=פוליאסטר, nylon=ניילון, denim=דנים (בד ג'ינס), fleece=פליז, leather=עור, faux_leather=דמוי עור, suede=זמש, canvas=קנבס, mesh=רשת נושמת, rubber=גומי, straw=קש, synthetic=סינתטי, metal=מתכת | — | עובדה | ✔ | ✔ | 4 השורשים\* | 3 |
| 4 | `fit` | גזרה | enum | slim=צמודה, regular=רגילה, relaxed=רפויה, oversized=אוברסייז | — | סולם | ✔ | ✔ | clothing | 4 |
| 5 | `pattern` | דוגמה | enum | solid=חלק, striped=פסים, checked=משבצות, floral=פרחוני, print=הדפס, dotted=נקודות, color_block=בלוקי צבע | — | עובדה | ✔ | ✔ | clothing, bags, accessories | 5 |
| 6 | `style` | סגנון | enum_list | casual=יומיומי, classic=קלאסי, elegant=אלגנטי, sporty=ספורטיבי, minimalist=מינימליסטי, trendy=אופנתי, modest=צנוע | 1–3 ערכים | סיווג (+`modest` מוגדר, §6.3) | ✔ | ✔ | clothing, footwear, bags, accessories | 6 |
| 7 | `season` | עונה | enum_list | spring=אביב, summer=קיץ, autumn=סתיו, winter=חורף, all_season=כל השנה | ‏`all_season` בלעדי | סיווג | ✔ | ✔ | clothing, footwear, accessories | 7 |
| 8 | `intended_use` | שימוש מיועד | enum_list | everyday=יומיומי, work=עבודה, events=אירועים ושמחות, sport=ספורט, running=ריצה, hiking=הליכה בשטח, travel=טיולים ונסיעות, school=בית ספר, home=בית ושינה | 1–3 ערכים | סיווג | ✔ | ✔ | clothing, footwear, bags | 8 |
| 9 | `fabric_weight` | עובי בד | enum | light=דק, medium=בינוני, heavy=עבה | — | סולם | ✔ | ✔ | clothing | 9 |
| 10 | `stretch` | בד נמתח | boolean | — | — | עובדה | ✔ | ✔ | clothing | 10 |
| 11 | `sleeve_length` | אורך שרוול | enum | sleeveless=ללא שרוולים, short=קצר, elbow=עד המרפק, three_quarter=3/4, long=ארוך | — | עובדה | ✔ | ✔ | tops, dresses, activewear, sleepwear | 11 |
| 12 | `neckline` | צווארון | enum | crew=עגול, high=גבוה, collared=צווארון חולצה, v_neck=בצורת V, boat=סירה, square=מרובע | — | עובדה | ✔ | ✔ | tops, dresses | 12 |
| 13 | `sheer` | שקוף למחצה | boolean | — | — | עובדה | ✔ | ✔ | tops, dresses, skirts | 13 |
| 14 | `garment_length` | אורך הבגד | enum | short=קצר, knee=עד הברך, midi=מידי, maxi=מקסי | — | עובדה | ✔ | ✔ | skirts, dresses, outerwear | 14 |
| 15 | `warmth_level` | רמת חום | enum | light=קל, medium=בינוני, warm=חם, very_warm=חם מאוד | — | סולם | ✔ | ✔ | knitwear, sweatshirts, outerwear, scarves, gloves | 15 |
| 16 | `hood` | ברדס | boolean | — | — | עובדה | ✔ | ✔ | sweatshirts, outerwear | 16 |
| 17 | `lining` | בטנה | boolean | — | — | עובדה | ✔ | ✔ | skirts, dresses, outerwear | 17 |
| 18 | `waterproof` | עמיד למים | boolean | — | — | עובדה | ✔ | ✔ | outerwear, footwear, bags | 18 |
| 19 | `water_resistant` | דוחה מים | boolean | — | — | עובדה | ✔ | ✔ | outerwear, footwear, bags | 19 |
| 20 | `closure_type` | סוג סגירה | enum | zipper=רוכסן, buttons=כפתורים, snaps=לחצניות, laces=שרוכים, velcro=סקוץ', buckle=אבזם, magnetic=סגירה מגנטית, drawstring=שרוך כיווץ, slip_on=ללא סגירה (שחילה) | — | עובדה | ✔ | ✔ | outerwear, footwear, bags, belts, wallets | 20 |
| 21 | `breathable` | נושם | boolean | — | — | עובדה | ✔ | ✔ | footwear, activewear | 21 |
| 22 | `sole_material` | חומר סוליה | enum | rubber=גומי, eva=קצף EVA, leather=עור, synthetic=סינתטי | — | עובדה | ✔ | ✔ | footwear | 22 |
| 23 | `cushioning` | ריפוד | enum | minimal=מינימלי, moderate=בינוני, high=גבוה | — | סולם | ✔ | ✔ | footwear | 23 |
| 24 | `outsole_grip` | אחיזת סוליה | enum | standard=רגילה, enhanced=מוגברת, trail=לשטח | — | סולם | ✔ | ✔ | footwear | 24 |
| 25 | `shoe_width` | רוחב נעל | enum | narrow=צרה, regular=רגילה, wide=רחבה | — | סולם | ✔ | ✔ | footwear | 25 |
| 26 | `heel_height_cm` | גובה עקב | decimal, `cm` | | 0–12, בצעדים של 0.5 | עובדה | ✔ | ✔ | footwear | 26 |
| 27 | `weight_g` | משקל | integer, `g` | | הנעלה 80–1500; תיקים 50–3000 | עובדה | ✔ | ✔ | footwear, bags | 27 |
| 28 | `capacity_liters` | נפח | decimal, `l` | | תיקי גב 5–40; תיקי נסיעה 20–120; ספרה עשרונית אחת לכל היותר | עובדה | ✔ | ✔ | backpacks, travel-bags | 28 |
| 29 | `compartments` | מספר תאים | integer | | 1–12 | עובדה | ✔ | ✔ | bags, wallets | 29 |
| 30 | `card_slots` | תאי כרטיסים | integer | | 1–20 | עובדה | ✔ | ✔ | wallets | 30 |
| 31 | `laptop_compartment` | תא למחשב נייד | boolean | — | — | עובדה | ✔ | ✔ | backpacks, laptop-bags | 31 |
| 32 | `max_laptop_inches` | גודל מחשב מרבי | decimal, `in` | | 11–18 | עובדה | ✔ | ✔ | backpacks, laptop-bags | 32 |
| 33 | `adjustable_straps` | רצועות מתכווננות | boolean | — | — | עובדה | ✔ | ✔ | bags | 33 |
| 34 | `height_cm` | גובה | decimal, `cm` | | 1–150 | עובדה | ✔ | ✘ | bags, wallets | 34 |
| 35 | `width_cm` | רוחב | decimal, `cm` | | 0.5–200 | עובדה | ✔ | ✘ | bags, wallets, belts, scarves | 35 |
| 36 | `depth_cm` | עומק | decimal, `cm` | | 0.5–80 | עובדה | ✔ | ✘ | bags | 36 |
| 37 | `length_cm` | אורך | decimal, `cm` | | 20–250 | עובדה | ✔ | ✘ | belts, scarves | 37 |
| 38 | `uv_protection` | הגנת UV | boolean | — | — | עובדה | ✔ | ✔ | sunglasses | 38 |
| 39 | `care_instructions` | הוראות טיפול | text | ≤200 תווים, עברית | — | עובדה | ✘ | ✘ | clothing, footwear, bags, accessories | 90 |

**החלטות:**
- **מאפייני חובה:** רק `brand`, `target_audience` ו-`material`. כל השאר אופציונליים.
  - ערך לא ידוע = **השמטת המפתח**, לעולם לא `null` (`AttributeJson.cs:91-93`).
  - `false` מפורש נכתב רק כשהעובדה ידועה.
- **מידות פיזיות (34–37) אינן searchable**, כדי לא להרעיש את ה-embedding. הן כן filterable.
- **`waterproof` ו-`water_resistant` נפרדים**, ונכתבים לפי כלל B-08.
- **`compartments`** = מספר התאים הראשיים בלבד. בארנק: תא שטרות ותא מטבעות. תאי כרטיסים נספרים רק ב-`card_slots`.
- **סדר ערכים ב-`enum_list`** כסדר ה-registry. סדר אחר הוא אזהרה (A-14).

### 6.2 תיאורים, שמות נרדפים והגדרות סולמות

**כללים:**
- `description`: באנגלית, ≤500 תווים. הוא מגדיר את המשמעות עבור מודל השפה של Phase 3.
- `synonyms`: עברית ואנגלית, ≤60 תווים לאחד, ללא כפילות בין מאפיינים (A-11).
- ה-`unit` נגזר מטבלת §6.1, ו-`null` בכל השאר.

| key | description | synonyms |
|---|---|---|
| brand | Product brand (synthetic house brands). The value is the brand code. | ["יצרן", "brand"] |
| target_audience | Who the product is designed for. Unisex adults = women+men; unisex kids = girls+boys. Adult and kid audiences are never combined on sized products. | ["קהל יעד", "for"] |
| material | Main outer material, the dominant one by surface. | ["בד", "עשוי מ", "material", "fabric"] |
| fit | Cut relative to the body: slim = close to the body; regular = standard ease; relaxed = loose; oversized = intentionally very loose. | ["גזרה", "fit"] |
| pattern | Surface pattern. solid = single color without pattern. | ["הדפס", "pattern"] |
| style | Subjective style tags, at most 3. modest is a catalog style tag based on the listed facts (sleeves to the elbow or longer, crew/high/collared neckline, not sheer, not slim fit; dresses and skirts midi or maxi); not a religious ruling. | ["סגנון", "style"] |
| season | Seasons the product suits. all_season cannot be combined with other values. | ["עונה", "season"] |
| intended_use | Main intended uses, at most 3. | ["מתאים ל", "use"] |
| fabric_weight | Fabric weight scale: light below 150 g/m2, medium 150-280 g/m2, heavy above 280 g/m2 (approximate). | ["עובי בד", "fabric weight"] |
| stretch | The fabric contains elastane or is knitted with noticeable stretch. | ["נמתח", "גמיש", "stretch"] |
| sleeve_length | Sleeve length: elbow = ends at the elbow; three_quarter = between elbow and wrist; long = reaches the wrist. | ["שרוול", "sleeve"] |
| neckline | Neckline shape: crew = round and close to the neck; high = rises above the collarbone (mock or turtle); collared = shirt collar; v_neck; boat = wide and shallow; square. | ["קו צוואר", "neckline"] |
| sheer | true = the fabric is see-through when worn without an additional layer. | ["שקוף", "שקיפות", "sheer"] |
| garment_length | Length: short = above the knee; knee = at the knee; midi = below the knee to mid-calf; maxi = to the ankle. Outerwear: short = hip length. | ["אורך הבגד", "garment length"] |
| warmth_level | Warmth scale by outdoor temperature: light 18C and above, medium 10-18C, warm 0-10C, very_warm below 0C. | ["חם", "warmth"] |
| hood | Has a hood, attached or detachable. | ["קפוצ'ון", "hood"] |
| lining | Has a full or partial inner lining. | ["מבוטן", "lining"] |
| waterproof | Fully waterproof: keeps water out in heavy rain and puddles (sealed seams). Stronger than water_resistant. | ["אטום למים", "waterproof"] |
| water_resistant | Repels light rain and splashes, but is not waterproof. | ["water resistant", "water repellent"] |
| closure_type | Main closure of the product. | ["סגירה", "closure"] |
| breathable | Built for airflow: mesh panels, perforation or a breathable membrane. | ["אוורור", "breathable"] |
| sole_material | Outsole material. | ["סוליה", "sole"] |
| cushioning | Midsole cushioning scale: minimal = thin, close ground feel; moderate = everyday comfort; high = thick cushioning for running or long standing. | ["בולם זעזועים", "cushioning"] |
| outsole_grip | Grip scale: standard = dry city surfaces; enhanced = wet or slippery surfaces; trail = deep lugs for off-road terrain. | ["אחיזה", "grip", "traction"] |
| shoe_width | Width relative to a standard last. | ["רגל רחבה", "shoe width"] |
| heel_height_cm | Heel height in centimeters measured at the back; 0 = flat. | ["עקב", "heel"] |
| weight_g | Weight in grams. Footwear: one shoe in size 40 (kids: size 30). Bags: empty. | ["קל משקל", "weight"] |
| capacity_liters | Internal volume in liters. | ["קיבולת", "capacity"] |
| compartments | Number of separate main compartments. Card slots are counted only in card_slots. | ["תאים", "compartments"] |
| card_slots | Number of dedicated card slots (wallets). | ["כרטיסי אשראי", "card slots"] |
| laptop_compartment | Has a dedicated padded laptop compartment. | ["תא מחשב", "laptop sleeve"] |
| max_laptop_inches | Largest laptop screen size in inches that the compartment fits. Present only when laptop_compartment is true. | ["מחשב עד", "laptop size"] |
| adjustable_straps | Straps can be adjusted in length. | ["רצועה מתכווננת", "adjustable"] |
| height_cm | External height in centimeters. | ["height"] |
| width_cm | External width in centimeters. Belts and scarves: width of the strap or fabric. | ["width"] |
| depth_cm | External depth in centimeters. | ["depth"] |
| length_cm | Total length in centimeters. Belts: buckle to tip. Scarves: end to end. | ["length"] |
| uv_protection | Lenses block 100% of UVA and UVB (UV400). | ["UV400", "uv"] |
| care_instructions | Care instructions in Hebrew, up to 200 characters. | ["כביסה", "care"] |

**הגדרות הסולמות** (לעקביות ה-LLM ולבדיקות סבירות):

| מאפיין | הגדרה | בדיקת סבירות (אזהרה) |
|---|---|---|
| `fit` | ‏slim = צמוד לגוף; regular = מרווח סטנדרטי; relaxed = רפוי; oversized = מרווח מאוד בכוונה | — |
| `fabric_weight` | ‏light < ‏150 ג'/מ"ר; medium ‏150–280; ‏heavy > ‏280 | ‏`heavy` עם `season: ["summer"]` בלבד |
| `warmth_level` | ‏light: 18°C ומעלה; ‏medium: ‏10–18°C; ‏warm: ‏0–10°C; ‏very_warm: מתחת ל-0°C | ‏`very_warm` עם `summer`; ‏`light` במעיל (coats) |
| `cushioning` | ‏minimal: סוליה דקה; moderate: יומיומי; high: עבה, לריצה ולעמידה ממושכת | ‏`minimal` בנעלי ריצה |
| `outsole_grip` | ‏standard: משטחים עירוניים יבשים; enhanced: משטחים רטובים; trail: זיזים עמוקים לשטח | ‏`trail` רק ב-hiking-boots, running-shoes ו-sandals |
| `shoe_width` | יחסית לאמום סטנדרטי | — |

### 6.3 `modest` — הגדרה אובייקטיבית

**מעמד התגית:** `modest` ("צנוע") הוא **תגית סגנון של הקטלוג** בלבד, ולא קביעה הלכתית.
- המערכת אינה טוענת שמוצר מתאים או אינו מתאים לשום כלל הלכתי.
- התגית אומרת רק שהמוצר עומד בקריטריונים העובדתיים שבטבלה.
- **לניסוח התשובות (Phase 4):** העוזר מתאר את העובדות (שרוול, צווארון, אורך) ואת התגית כפי שהן. הוא אינו מוסיף קביעה כמו "כשר" או "מתאים לפי ההלכה".
- **ה-`description` של `style`** יכלול את המשפט "Catalog style tag based on the listed facts; not a religious ruling."

**העיקרון:** הערך `modest` ב-`style` הוא **מסקנה דטרמיניסטית מעובדות**, ולא שיפוט חופשי.
- העובדות עצמן (`sleeve_length`, `neckline`, `sheer`, `garment_length`) הן מאפיינים filterable בפני עצמם.
- לכן משתמש יכול לבקש עובדה מדויקת ("שרוול ארוך"), בלי להסתמך על התגית.

**כלל B-07 (שגיאה):** `modest` מותר רק כשכל התנאים שחלים על העלה מתקיימים, **וכל העובדות הנדרשות קיימות במפורש**. מפתח חסר = התגית אסורה.

| תנאי | tops (t-shirts, shirts-blouses, knitwear, sweatshirts) | dresses | skirts |
|---|:---:|:---:|:---:|
| ‏`sleeve_length` ∈ {elbow, three_quarter, long} | ✔ | ✔ | — |
| ‏`neckline` ∈ {crew, high, collared} | ✔ | ✔ | — |
| ‏`garment_length` ∈ {midi, maxi} | — | ✔ | ✔ |
| ‏`sheer` = false | ✔ | ✔ | ✔ |
| ‏`fit` ≠ slim | ✔ | ✔ | ✔ |

- **מותר רק בעלים** t-shirts, shirts-blouses, knitwear, sweatshirts, dresses ו-skirts, ולקהלים women או girls. בכל שאר העלים זו שגיאה.
- **הכיוון ההפוך אינו חובה:** מוצר שעומד בתנאים אינו חייב לשאת את התגית. אבל אם `style` מכיל `classic` או `elegant`, ובגד מסוג dresses או skirts עומד בתנאים בלי התגית, תופיע אזהרה (B-07W) לבדיקה ידנית.
- **מכסה:** לפחות 25 מוצרים עם `modest` (C-11), כדי שתהיה לתרחיש משמעות בחיפוש.
- **הגדרה ל-description של `style`:** ראו §6.2. היא כוללת את הקריטריונים ואת ההבהרה שאין זו קביעה הלכתית.

---

## 7. מילון צבעים (40)

**כללים:**
- `colorFamily` מתוך **14 משפחות סגורות**: `black`, `white`, `gray`, `beige`, `brown`, `blue`, `green`, `red`, `pink`, `purple`, `yellow`, `orange`, `metallic`, `multi`.
  - הקוד מקבל כל code (`Color.cs:24`), ולכן האכיפה בוולידטור (B-01). 💡 CHECK במסד.
- `skuAbbr` אינו שדה ייבוא. הוא קבוע במסמך, ומשמש לבניית SKU, כי `_` אסור ב-SKU (`CatalogFormats.cs:25`). כל `skuAbbr` ייחודי (U-14).
- **הקוד `general` שמור** ל-storageKey (§11.3), ואסור כקוד צבע.

| code | nameHe | family | hex | skuAbbr |
|---|---|---|---|---|
| black | שחור | black | #000000 | BLK |
| white | לבן | white | #FFFFFF | WHT |
| off_white | אוף-וייט | white | #F5F3EE | OWH |
| cream | קרם | white | #F3E9D2 | CRM |
| light_gray | אפור בהיר | gray | #C8C8C8 | LGR |
| gray | אפור | gray | #808080 | GRY |
| charcoal | אפור פחם | gray | #36454F | CHR |
| beige | בז' | beige | #D8C3A5 | BEI |
| sand | חול | beige | #C2B280 | SND |
| camel | קאמל | beige | #C19A6B | CML |
| brown | חום | brown | #6F4E37 | BRN |
| chocolate | שוקולד | brown | #3E2723 | CHO |
| cognac | קוניאק | brown | #9A463D | CGN |
| navy | כחול נייבי | blue | #1F2A44 | NVY |
| blue | כחול | blue | #1E5AA8 | BLU |
| royal_blue | כחול רויאל | blue | #2747C8 | RYL |
| light_blue | תכלת | blue | #8EC5E8 | LBL |
| denim_blue | כחול ג'ינס | blue | #4F6D8F | DNM |
| turquoise | טורקיז | blue | #40C4C4 | TRQ |
| green | ירוק | green | #2E7D32 | GRN |
| olive | ירוק זית | green | #6B6B2A | OLV |
| khaki | חאקי | green | #8A8A5C | KHK |
| forest_green | ירוק יער | green | #1F4D2B | FRS |
| mint | מנטה | green | #A8E6CF | MNT |
| sage | ירוק מרווה | green | #9CAF88 | SAG |
| red | אדום | red | #C62828 | RED |
| burgundy | בורדו | red | #800020 | BRG |
| pink | ורוד | pink | #F06292 | PNK |
| light_pink | ורוד בהיר | pink | #F8C8DC | LPK |
| fuchsia | פוקסיה | pink | #D81B84 | FCS |
| lilac | לילך | purple | #C8A2C8 | LLC |
| purple | סגול | purple | #6A1B9A | PRP |
| yellow | צהוב | yellow | #FBC02D | YLW |
| mustard | חרדל | yellow | #C9A227 | MST |
| orange | כתום | orange | #EF6C00 | ORG |
| coral | קורל | orange | #FF7F50 | CRL |
| rust | חמרה | orange | #B7410E | RST |
| gold | זהב | metallic | #C9A646 | GLD |
| silver | כסף | metallic | #BFC1C2 | SLV |
| multicolor | צבעוני | multi | #9E9E9E | MLT |

**כללי שימוש:**
- **צבע ה-SKU = הצבע הדומיננטי.** הדוגמה נקבעת ב-`pattern`. למשל: חולצת פסים כחול-לבן = `navy` + `pattern: striped`. ✅
- **`multicolor`** רק כשאין צבע דומיננטי. מוצר כזה לא יתאים לחיפוש "כחול", וזו התנהגות נכונה. ✅
- **`metallic`** (gold, silver) רק בהנעלה, בתיקים ובאביזרים. בביגוד זו אזהרה (B-14).
- **מוצר בלי צבע** (וריאנטים עם `colorCode: null`) מותר בקוד (`Product.cs:118-123`). בקטלוג ההדגמה הוא אסור (B-13), כי מוצר כזה לא נמצא בחיפוש לפי צבע.
- **לכל מוצר 1–4 צבעים.** ‏C-12 דורש לפחות 10 מוצרים עם 3 צבעים ומעלה, לשאלות המשך מסוג "ובצבע אחר?".

---

## 8. מערכות מידות

| מערכת | שימוש | תוויות → sortOrder | סטטוס |
|---|---|---|---|
| `clothing_alpha` | ביגוד מבוגרים (W, M, U); כובעים, כפפות וחגורות למבוגרים | XXS→5, XS→10, S→20, M→30, L→40, XL→50, XXL→60, XXXL→70 | ✅ |
| `clothing_eu` | **נשים בלבד**, בעלים jeans, trousers, skirts, dresses | 34→340, 36→360, 38→380, 40→400, 42→420, 44→440, 46→460, 48→480 | ✅ |
| `kids_eu` | ביגוד ילדים (G, B), לפי גובה הילד בס"מ | 92→92, 98→98, 104→104, 110→110, 116→116, 122→122, 128→128, 134→134, 140→140, 146→146, 152→152, 158→158, 164→164 | 🔧 קוד, CHECK ומיגרציה |
| `footwear_eu` | הנעלה לכל הקהלים | 20…46 בשלמים, sortOrder = מידה×10 (200…460) | ✅ |
| ללא מידה | תיקים, צעיפים, ארנקים, משקפיים; כובעים וכפפות לילדים; כובעים בגודל אחד | — | ✅ |

**סה"כ מידות ב-registry:** 8 + 8 + 13 + 27 = **56**.
- `sortOrder` ייחודי בכל מערכת, ואין התנגשות בטבלה. ✅
- התוויות אינן מכילות נקודה, ולכן הן תקינות גם ב-SKU. אין חצאי מידות.

**מיפוי גיל ל-`kids_eu` — הערכה בלבד, לא עובדה:**
- **העובדה היחידה בנתונים היא המידה** (גובה הילד בס"מ). הגיל בטבלה הוא הערכה מקובלת, וילדים באותו גיל נבדלים בגובה.
- המיפוי **אינו נשמר ב-DB** (אין שדה תיאור למידה, `Size.cs`), ואינו נכנס לנתוני המוצר או לתיאורים. כלל B-23 (אזהרה): אסור לכתוב בתיאור "מתאים לגיל X" כעובדה.
- **ב-Phase 3** 🔧 כלי החיפוש ימיר גיל ל**טווח** מידות לפי טבלה קבועה ב-.NET, ולא למידה אחת. למשל: "לגיל 6" → `kids_eu` ‏116–122.
- **ניסוח התשובה (Phase 4):** העוזר מציג את המידה, ומציין שהתאמת הגיל משוערת. למשל: "מידה 116, בדרך כלל מתאימה לגיל 5–6; מומלץ לבדוק לפי גובה הילד".

| מידה | גובה (ס"מ) | גיל משוער (הערכה) |
|---|---|---|
| 92 | 87–92 | 1.5–2 |
| 98 | 93–98 | 2–3 |
| 104 | 99–104 | 3–4 |
| 110 | 105–110 | 4–5 |
| 116 | 111–116 | 5–6 |
| 122 | 117–122 | 6–7 |
| 128 | 123–128 | 7–8 |
| 134 | 129–134 | 8–9 |
| 140 | 135–140 | 9–10 |
| 146 | 141–146 | 10–11 |
| 152 | 147–152 | 11–12 |
| 158 | 153–158 | 12–13 |
| 164 | 159–164 | 13–14 |

**התאמת קהל למערכת מידות** (כלל B-03, שגיאה):

| קהל (`target_audience`) | מערכות מותרות | טווח `footwear_eu` |
|---|---|---|
| `["women"]` | clothing_alpha, clothing_eu, footwear_eu | 35–42 |
| `["men"]` | clothing_alpha, footwear_eu | 39–46 |
| `["women","men"]` (U) | clothing_alpha, footwear_eu | 36–46 |
| `["girls"]` / `["boys"]` | kids_eu, footwear_eu | 20–39 (ילדים 20–35, נוער 36–39) |
| `["girls","boys"]` (K) | ללא מידה בלבד | — |
| ערבוב של מבוגרים וילדים | **אסור** במוצר עם מידות; מותר רק במוצר ללא מידה (B-04) | — |

**רצפי מידות טיפוסיים** (אזהרה על חריגה, V-14):
- נשים: alpha XS–XL, או EU 36–44.
- גברים: S–XXL.
- ילדים: 4–7 מידות רצופות, בין 92 ל-164.
- נעליים לנשים 36–41, לגברים 40–45, לילדים ולנוער: רצף של 5–6 מידות.
- **פערים ברצף מותרים** רק כשהם מכוונים (למשל מידה שאזלה), ולכן הם אזהרה בלבד.

**`clothing_eu`** מותר רק לקהל `["women"]` ובעלים jeans, trousers, skirts ו-dresses (B-05). המטרה היא ש-"38" יהיה חד-משמעי לפי ההקשר (תרחיש F20).

---

## 9. יחידות

| קוד קנוני (נשמר ב-`unit`) | תצוגה בעברית | מאפיינים |
|---|---|---|
| `cm` | ס״מ | heel_height_cm, height_cm, width_cm, depth_cm, length_cm |
| `l` | ליטר | capacity_liters |
| `g` | גרם | weight_g |
| `in` | אינץ' | max_laptop_inches |

**כללים:**
- **`unit` הוא קוד מתוך הרשימה הסגורה**, ומותר רק ב-integer וב-decimal. `compartments` ו-`card_slots` ללא יחידה.
- **התצוגה** במסמך החיפוש ובממשק תהיה בעברית: "נפח: 22.5 ליטר", "גובה עקב: 3 ס״מ". ‏`ס״מ` נכתב עם גרשיים עבריים (U+05F4).
- **תאימות ל-dev seed:** הוא כבר משתמש ב-`"l"` (`dev-catalog.json:64`). ✅
- **מימוש** 🔧:
  - רשימה סגורה ב-Domain: שגיאה `unsupported_unit` ב-`AttributeDefinition.cs:54-57`.
  - תצוגה בעברית ב-`SearchDocumentBuilder.cs:63`.
  - קידום הגרסה ל-`catalog-doc-v2` (`SearchDocumentBuilder.cs:24`). כל המסמכים יהפכו ל-pending ויעברו embedding מחדש. זה ההתנהגות המתוכננת.
  - עדכון הציפייה ב-`SearchDocumentTests.cs:108` מ-`22.5 l` ל-`22.5 ליטר`.
  - 💡 CHECK במסד על `attribute_definitions.unit`.

---

## 10. מחירים, מלאי ומבצעים

### 10.1 טווחי מחיר (₪)

**רצועות לפי רמת המותג:** החישוב הוא אחוז מהטווח \[min, max] של העלה.
- **value:** ‏0–40%
- **mid:** ‏20–80%
- **premium:** ‏60–100%

**חומרה:**
- מחיר מחוץ לטווח העלה: **שגיאה** (V-08).
- מחיר מחוץ לרצועת הרמה: **אזהרה**.
- טווח הילדים חל כשהקהל הוא G, B או K.

| עלה | מבוגרים | ילדים | | עלה | מבוגרים | ילדים |
|---|---|---|---|---|---|---|
| t-shirts | 39.90–149.90 | 29.90–79.90 | | casual-sneakers | 179.90–499.90 | 119.90–249.90 |
| shirts-blouses | 99.90–349.90 | 59.90–129.90 | | running-shoes | 249.90–699.90 | 149.90–299.90 |
| knitwear | 119.90–449.90 | 69.90–149.90 | | training-shoes | 199.90–549.90 | 129.90–249.90 |
| sweatshirts | 99.90–299.90 | 59.90–139.90 | | fashion-boots | 249.90–899.90 | 149.90–299.90 |
| jeans | 149.90–399.90 | 79.90–159.90 | | hiking-boots | 299.90–899.90 | 179.90–329.90 |
| trousers | 119.90–399.90 | 59.90–139.90 | | sandals | 89.90–349.90 | 59.90–179.90 |
| shorts | 69.90–179.90 | 39.90–89.90 | | slippers | 39.90–149.90 | 29.90–99.90 |
| skirts | 99.90–349.90 | 59.90–119.90 | | flats | 129.90–399.90 | 89.90–199.90 |
| dresses | 149.90–699.90 | 79.90–249.90 | | heels | 199.90–699.90 | — |
| coats | 299.90–999.90 | 149.90–349.90 | | loafers-oxfords | 249.90–799.90 | 149.90–279.90 |
| jackets | 199.90–699.90 | 119.90–279.90 | | backpacks | 99.90–499.90 | 129.90–299.90 |
| raincoats | 149.90–499.90 | 89.90–199.90 | | handbags | 199.90–999.90 | — |
| activewear | 59.90–249.90 | 39.90–119.90 | | crossbody-bags | 149.90–699.90 | — |
| sleepwear | 69.90–199.90 | 49.90–119.90 | | tote-bags | 99.90–499.90 | — |
| hats | 39.90–179.90 | 29.90–89.90 | | travel-bags | 249.90–999.90 | — |
| scarves | 49.90–249.90 | — | | laptop-bags | 199.90–599.90 | — |
| belts | 79.90–349.90 | — | | wallets | 79.90–399.90 | — |
| gloves | 49.90–249.90 | 29.90–89.90 | | sunglasses | 99.90–449.90 | — |

**כללי מחיר:**
- **סיומת:** ‎.90 או ‎.00. חריגה היא אזהרה (V-08W), וחריגים מכוונים קיימים בפיקסצ'רים (F06: ‏300.01).
- **פיזור בתוך מוצר:** ההפרש בין המחיר הרגיל הגבוה לנמוך ≤25% (אזהרה, V-09).
  - בדרך כלל לכל ה-SKUs אותו מחיר.
  - מותרת תוספת של 10–30 ₪ למידות XXL/XXXL ולמידות נעליים גבוהות.
- **מטבע:** ₪. אין שדה מטבע בפורמט.

### 10.2 מבצעים

- **"במבצע"** = ‏`salePrice` קיים ו-`salePrice < price`. החישוב ברמת ה-SKU (`ProductVariant.cs:43`). אין קטגוריה ואין דגל. ✅
- **`salePrice < price` ממש:** שוויון מותר בקוד (`ProductVariant.cs:51-55`), אבל הוא שגיאה בוולידטור (V-06), כי אין לו משמעות.
- **הנחה:** 10%–50% מהמחיר הרגיל. מחוץ לטווח: אזהרה. מעל 70%: שגיאה (V-07).
- **מבצע ברמת צבע:** לכל ה-SKUs של אותו (מוצר, צבע) אותו `salePrice`. חריגה היא אזהרה (V-10), והפיקסצ'רים F07 חורגים בכוונה.
- **כמות:** 54–66 מוצרים עם SKU אחד במבצע לפחות (C-05).

### 10.3 מלאי ופעילות

| מדד | יעד | כלל |
|---|---|---|
| SKUs פעילים במלאי 0 | 12%–15% | C-04 (אזהרה) |
| SKUs במלאי 1 | ≥5 | F16 |
| מלאי טיפוסי | 1–40; מעט 41–200 | ‏>200 אזהרה; ‏>1000 שגיאה (V-11) |
| SKUs לא פעילים (`isActive: false`) | כ-2%, ומהם ≥3 עם מלאי חיובי | F16 |
| מוצרים פעילים שכל ה-SKUs שלהם במלאי 0 | 9 | C-07 |
| מוצרים לא פעילים | 9. הם עומדים בכל הכללים, כולל מאפייני חובה | C-06 |
| וריאנטים למוצר | 1–40 | ‏>40 אזהרה |

---

## 11. מוסכמות מזהים

### 11.1 slug מוצר

`{brand-code עם מקפים}-{מתאר הדגם}`, למשל `stride-lab-court-leather-sneaker`.
- **מתאר הדגם:** 2–5 מילים באנגלית, באותיות קטנות, מופרדות במקף. ללא צבע (מוצר יכול להיות בכמה צבעים), ללא מחיר וללא מידה.
- ‏≤64 תווים, ייחודי (U-06), ותואם `^[a-z0-9]+(-[a-z0-9]+)*$`.
- **בדיקה:** ה-slug מתחיל בקוד המותג של המוצר (B-17, שגיאה).

### 11.2 SKU

**תבנית:** `{D}-{TTT}-{NNNN}[-{CCC}][-{SIZE}]`

| חלק | משמעות | ערכים |
|---|---|---|
| `D` | מחלקה | **W** ביגוד נשים, **M** ביגוד גברים, **U** ביגוד יוניסקס למבוגרים, **K** ביגוד ילדים, **F** הנעלה (כל הקהלים), **B** תיקים, **A** אביזרים |
| `TTT` | קוד העלה | עמודת "קוד" ב-§3 |
| `NNNN` | מספר דגם, 4 ספרות | רציף לכל צירוף (D, TTT), החל מ-0001. בכל מקטע ייצור מוקצה טווח משלו |
| `CCC` | צבע | ‏`skuAbbr` (§7). קיים אם ורק אם לווריאנט יש צבע |
| `SIZE` | מידה | התווית כפי שהיא (`M`, `38`, `116`, `XXXL`). קיימת אם ורק אם לווריאנט יש מידה |

**כללים:**
- **"קוד דגם"** = ‏`{D}-{TTT}-{NNNN}`. הוא משותף לכל הווריאנטים של מוצר, וייחודי בין מוצרים (U-09).
- **D נגזר מהשורש ומהקהל** בביגוד:
  - `["women"]` → W
  - `["men"]` → M
  - `["women","men"]` → U
  - `["girls"]` או `["boys"]` → K
- **בדיקה (V-04):** הוולידטור **בונה** את ה-SKU הצפוי מהמוצר ומהווריאנט, ומשווה התאמה מלאה. אין פענוח של המחרוזת: גם `XXL` הוא שלוש אותיות כמו קוד צבע, ולכן פענוח היה דו-משמעי.
- **אורך מרבי:** ‏`F-SNK-0012-WHT-38` = 17 תווים; הארוך ביותר ≈21. מתחת לגבול 40. ✅

### 11.3 storageKey

**תבנית:** `catalog/products/{slug}/{NN}-{view}-{colorCode|general}.webp`

| חלק | כלל |
|---|---|
| `{slug}` | ה-slug של המוצר |
| `{NN}` | ‏`displayOrder` בשתי ספרות. התמונה הראשית תמיד `00` |
| `{view}` | ‏`front`, `back`, `side`, `three_quarter`, `top`, `detail`, `interior`, `pair` |
| `{colorCode}` | קוד הצבע של התמונה, או `general` כש-`colorCode` הוא null |

**כללים:**
- **התמונה הראשית:** ‏`displayOrder: 0`, ‏`isPrimary: true`, וצבע **הווריאנט הראשון** במוצר.
- **תמונות צבע:** ‏`01`, `02` …, לפי סדר ההופעה הראשונה של כל צבע בווריאנטים.
- **תמונה אחת לכל צבע.** מבטים נוספים (`detail`, `interior`) אינם בתקציב 750, והם 💡.
- **ה-view לפי סוג המוצר:**
  - ביגוד: `front`. הבגד מוצג על בובת ראווה בלתי נראית (ghost mannequin), כך שלא רואים בובה.
  - הנעלה: `three_quarter`, נעל בודדת.
  - תיקים, ארנקים ומשקפיים: `front`.
  - צעיפים, חגורות וכפפות: `top`.
  - כובעים: `three_quarter`.
- **הבדיקה (I-03)** בונה את המפתח הצפוי ומשווה. המפתח ייחודי בכל הקבצים (U-08). ‏`general` שמור.

---

## 12. חוזה JSON (`formatVersion: 1`)

**מקור האמת בקוד:**
- DTOs: `CatalogImportFile.cs:13-79`
- קורא: `CatalogImportJson.cs:13-21`
- ייבוא: `CatalogImportService.cs`
- כללים: ה-Domain

החוזה **אינו משנה את פורמט הייבוא**. ההרחבות היחידות הן `kids_eu` ורשימת היחידות 🔧.

### 12.1 כללי קריאה

| כלל | מקור | סטטוס |
|---|---|---|
| ‏UTF-8 ללא BOM, ‏camelCase, תלוי-רישיות | `CatalogImportJson.cs:15-16` | ✅ |
| שדה לא מוכר → דחייה | `UnmappedMemberHandling.Disallow` | ✅ |
| `null` בשדה שאינו nullable → דחייה | `RespectNullableAnnotations` | ✅ |
| מספר כמחרוזת → דחייה | `NumberHandling.Strict` | ✅ |
| הערות JSON אסורות | `ReadCommentHandling.Disallow` | ✅ |
| **שדה חסר לגמרי** | כנראה מקבל ברירת מחדל בשקט (`RespectRequiredConstructorParameters` כבוי) | 🟡 לא נבדק → 🔧 להפעיל ולבדוק. **החוזה דורש לכתוב כל שדה במפורש**, וה-Schema אוכף זאת (S-02) |
| ייבוא נעצר בשגיאה הראשונה, בטרנזקציה אחת | `CatalogConsistency.cs:42` | ✅. הוולידטור אוסף את כל השגיאות לפני כן |
| אורכי טקסט נמדדים אחרי NFC, צמצום רווחים ו-trim | `CatalogFormats.cs:86-101, 117-118` | ✅ |
| כסף: ‏>0, עד 2 ספרות עשרוניות, ≤9,999,999,999.99 | `CatalogFormats.cs` | ✅. ה-Schema אינו בודק ספרות (בעיית דיוק של float), ולכן הבדיקה ב-S-06 בפענוח עשרוני |

### 12.2 שדות

**שורש:**

| שדה | JSON | כלל בחוזה |
|---|---|---|
| `formatVersion` | integer | בדיוק `1` |
| `colors`, `sizes`, `attributeDefinitions`, `categories` | array | בקובץ registry: מלאים. בקובץ מוצרים: `[]` (S-07) |
| `products` | array | בקובץ registry: `[]`. בקובץ מוצרים: ≥1 |

**`colors[]`:** ‏`code` (code ≤40), ‏`nameHe` (1–50), ‏`colorFamily` (14 המשפחות), ‏`hexCode` (`^#[0-9A-F]{6}$`). כל השדות חובה.

**`sizes[]`:** ‏`sizeSystem` (4 המערכות), ‏`label` (1–16, אותיות גדולות), ‏`sortOrder` (≥0). כל השדות חובה.

**`attributeDefinitions[]`:**

| שדה | JSON | nullable | כלל |
|---|---|---|---|
| `key` | string | לא | code ≤40 |
| `labelHe` | string | לא | 1–100 |
| `description` | string | לא | 1–500 |
| `dataType` | string | לא | `boolean`, `integer`, `decimal`, `text`, `enum`, `enum_list` |
| `allowedValues` | array of `{value, labelHe}` | כן | מערך (1–100) ב-enum וב-enum_list; ‏null בשאר |
| `unit` | string | כן | `cm`, `l`, `g`, `in` רק ב-integer/decimal; ‏null בשאר 🔧 |
| `synonyms` | array of string | כן | כל אחד 1–60 |
| `isFilterable`, `isSearchable` | boolean | לא | |

**`categories[]`:**

| שדה | JSON | nullable | כלל |
|---|---|---|---|
| `slug` | string | לא | slug ≤64 |
| `parentSlug` | string | כן | מופיע **מוקדם יותר בקובץ** |
| `nameHe` | string | לא | 1–100 |
| `descriptionHe` | string | כן | בחוזה תמיד `null` |
| `displayOrder` | integer | לא | ≥0 |
| `isActive` | boolean | לא | |
| `allowedSizeSystems` | array of string | כן | ‏null = ירושה; ‏`[]` = ללא מידות |
| `attributes` | array of `{key, isRequired, displayOrder}` | כן | ‏null כשאין שיוכים |

**`products[]`:**

| שדה | JSON | nullable | כלל |
|---|---|---|---|
| `slug` | string | לא | §11.1 |
| `primaryCategorySlug` | string | לא | עלה עם קוד SKU (R-03) |
| `additionalCategorySlugs` | array of string | כן | קולקציות או עלי מוצר נוספים, לפי §3.1 (R-04, R-09, B-21, B-22); ‏null כשאין |
| `nameHe` | string | לא | 1–200. מומלץ 2–8 מילים, בלי שם מותג ובלי צבע (B-12) |
| `descriptionHe` | string | לא | 1–4000. מומלץ 150–600 (B-16). בלי מחיר, מלאי ומבצע (B-11) |
| `attributes` | object | לא | ‏boolean, מספר, מחרוזת או מערך מחרוזות; אין null ואין קינון |
| `isActive` | boolean | לא | |
| `variants` | array | לא | ≥1 |
| `images` | array | לא | **בדיוק אחת: הראשית** (I-01). תמונות הצבע מתווספות אחר כך, ב-`image-attachments.json` (§14.5) |

**`products[].variants[]`:**
- `sku`: §11.2.
- `colorCode`: חובה בקטלוג ההדגמה (B-13).
- `sizeSystem` ו-`sizeLabel`: שניהם יחד, או ששניהם null.
- `price`: ‏§10.1.
- `salePrice`: ‏null, או נמוך ממש מ-`price`.
- `stockQuantity`: ‏0…1000.
- `isActive`: **חובה במפורש** (ב-DTO ברירת המחדל היא true).

**`products[].images[]`:**
- `storageKey`: §11.3.
- `colorCode`: צבע של אחד הווריאנטים.
- `altText`: ‏1–200, עברית.
- `displayOrder` ו-`isPrimary`.

### 12.3 JSON Schema ‏(draft 2020-12)

**ה-Schema אוכף:**
- מבנה, שדות חובה ושדות אסורים.
- פורמטים, אורכים וטווחים בסיסיים.
- התאמה בין `allowedValues` ו-`unit` ל-`dataType`.
- זוג המידה (`sizeSystem` ו-`sizeLabel`).

**ה-Schema אינו אוכף:** ייחודיות, הפניות, ערכי מאפיינים לפי ה-registry וכללים עסקיים. אלה כללי §15.

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "https://example.invalid/catalog-import-v1.schema.json",
  "title": "ELAD catalog import, formatVersion 1 (contract v2)",
  "type": "object",
  "additionalProperties": false,
  "required": ["formatVersion", "colors", "sizes", "attributeDefinitions", "categories", "products"],
  "properties": {
    "formatVersion": { "const": 1 },
    "colors": { "type": "array", "items": { "$ref": "#/$defs/color" } },
    "sizes": { "type": "array", "items": { "$ref": "#/$defs/size" } },
    "attributeDefinitions": { "type": "array", "items": { "$ref": "#/$defs/attributeDefinition" } },
    "categories": { "type": "array", "items": { "$ref": "#/$defs/category" } },
    "products": { "type": "array", "items": { "$ref": "#/$defs/product" } }
  },
  "$defs": {
    "slug": { "type": "string", "maxLength": 64, "pattern": "^[a-z0-9]+(-[a-z0-9]+)*$" },
    "code": { "type": "string", "maxLength": 40, "pattern": "^[a-z][a-z0-9_]*$" },
    "sku": { "type": "string", "maxLength": 40, "pattern": "^[A-Z0-9]+(-[A-Z0-9]+)*$" },
    "sizeSystem": { "enum": ["clothing_alpha", "clothing_eu", "kids_eu", "footwear_eu"] },
    "colorFamily": { "enum": ["black", "white", "gray", "beige", "brown", "blue", "green", "red", "pink", "purple", "yellow", "orange", "metallic", "multi"] },
    "unit": { "enum": ["cm", "l", "g", "in"] },
    "text": { "type": "string", "minLength": 1, "pattern": "\\S" },
    "money": { "type": "number", "exclusiveMinimum": 0, "maximum": 9999999999.99 },
    "order": { "type": "integer", "minimum": 0, "maximum": 2147483647 },
    "storageKey": {
      "type": "string", "maxLength": 300, "pattern": "^[a-z0-9][a-z0-9/_.-]*$",
      "not": { "anyOf": [ { "pattern": "\\.\\." }, { "pattern": "//" }, { "pattern": "/$" } ] }
    },
    "color": {
      "type": "object", "additionalProperties": false,
      "required": ["code", "nameHe", "colorFamily", "hexCode"],
      "properties": {
        "code": { "$ref": "#/$defs/code" },
        "nameHe": { "allOf": [ { "$ref": "#/$defs/text" }, { "type": "string", "maxLength": 50 } ] },
        "colorFamily": { "$ref": "#/$defs/colorFamily" },
        "hexCode": { "type": "string", "pattern": "^#[0-9A-F]{6}$" }
      }
    },
    "size": {
      "type": "object", "additionalProperties": false,
      "required": ["sizeSystem", "label", "sortOrder"],
      "properties": {
        "sizeSystem": { "$ref": "#/$defs/sizeSystem" },
        "label": { "type": "string", "minLength": 1, "maxLength": 16, "pattern": "^[A-Z0-9]+$" },
        "sortOrder": { "$ref": "#/$defs/order" }
      }
    },
    "allowedValue": {
      "type": "object", "additionalProperties": false,
      "required": ["value", "labelHe"],
      "properties": {
        "value": { "$ref": "#/$defs/code" },
        "labelHe": { "allOf": [ { "$ref": "#/$defs/text" }, { "type": "string", "maxLength": 100 } ] }
      }
    },
    "attributeDefinition": {
      "type": "object", "additionalProperties": false,
      "required": ["key", "labelHe", "description", "dataType", "allowedValues", "unit", "synonyms", "isFilterable", "isSearchable"],
      "properties": {
        "key": { "$ref": "#/$defs/code" },
        "labelHe": { "allOf": [ { "$ref": "#/$defs/text" }, { "type": "string", "maxLength": 100 } ] },
        "description": { "allOf": [ { "$ref": "#/$defs/text" }, { "type": "string", "maxLength": 500 } ] },
        "dataType": { "enum": ["boolean", "integer", "decimal", "text", "enum", "enum_list"] },
        "allowedValues": {
          "anyOf": [
            { "type": "array", "minItems": 1, "maxItems": 100, "items": { "$ref": "#/$defs/allowedValue" } },
            { "type": "null" }
          ]
        },
        "unit": { "anyOf": [ { "$ref": "#/$defs/unit" }, { "type": "null" } ] },
        "synonyms": {
          "anyOf": [
            { "type": "array", "uniqueItems": true, "items": { "allOf": [ { "$ref": "#/$defs/text" }, { "type": "string", "maxLength": 60 } ] } },
            { "type": "null" }
          ]
        },
        "isFilterable": { "type": "boolean" },
        "isSearchable": { "type": "boolean" }
      },
      "allOf": [
        {
          "if": { "properties": { "dataType": { "enum": ["enum", "enum_list"] } } },
          "then": { "properties": { "allowedValues": { "type": "array" } } },
          "else": { "properties": { "allowedValues": { "type": "null" } } }
        },
        {
          "if": { "properties": { "dataType": { "enum": ["integer", "decimal"] } } },
          "then": true,
          "else": { "properties": { "unit": { "type": "null" } } }
        }
      ]
    },
    "categoryAttribute": {
      "type": "object", "additionalProperties": false,
      "required": ["key", "isRequired", "displayOrder"],
      "properties": {
        "key": { "$ref": "#/$defs/code" },
        "isRequired": { "type": "boolean" },
        "displayOrder": { "$ref": "#/$defs/order" }
      }
    },
    "category": {
      "type": "object", "additionalProperties": false,
      "required": ["slug", "parentSlug", "nameHe", "descriptionHe", "displayOrder", "isActive", "allowedSizeSystems", "attributes"],
      "properties": {
        "slug": { "$ref": "#/$defs/slug" },
        "parentSlug": { "anyOf": [ { "$ref": "#/$defs/slug" }, { "type": "null" } ] },
        "nameHe": { "allOf": [ { "$ref": "#/$defs/text" }, { "type": "string", "maxLength": 100 } ] },
        "descriptionHe": { "anyOf": [ { "type": "string", "maxLength": 1000 }, { "type": "null" } ] },
        "displayOrder": { "$ref": "#/$defs/order" },
        "isActive": { "type": "boolean" },
        "allowedSizeSystems": {
          "anyOf": [ { "type": "array", "uniqueItems": true, "items": { "$ref": "#/$defs/sizeSystem" } }, { "type": "null" } ]
        },
        "attributes": {
          "anyOf": [ { "type": "array", "minItems": 1, "items": { "$ref": "#/$defs/categoryAttribute" } }, { "type": "null" } ]
        }
      }
    },
    "attributeValue": {
      "oneOf": [
        { "type": "boolean" },
        { "type": "number" },
        { "type": "string", "minLength": 1, "maxLength": 200, "pattern": "\\S" },
        { "type": "array", "minItems": 1, "uniqueItems": true, "items": { "$ref": "#/$defs/code" } }
      ]
    },
    "variant": {
      "type": "object", "additionalProperties": false,
      "required": ["sku", "colorCode", "sizeSystem", "sizeLabel", "price", "salePrice", "stockQuantity", "isActive"],
      "properties": {
        "sku": { "$ref": "#/$defs/sku" },
        "colorCode": { "anyOf": [ { "$ref": "#/$defs/code" }, { "type": "null" } ] },
        "sizeSystem": { "anyOf": [ { "$ref": "#/$defs/sizeSystem" }, { "type": "null" } ] },
        "sizeLabel": { "anyOf": [ { "type": "string", "minLength": 1, "maxLength": 16, "pattern": "^[A-Z0-9]+$" }, { "type": "null" } ] },
        "price": { "$ref": "#/$defs/money" },
        "salePrice": { "anyOf": [ { "$ref": "#/$defs/money" }, { "type": "null" } ] },
        "stockQuantity": { "type": "integer", "minimum": 0, "maximum": 2147483647 },
        "isActive": { "type": "boolean" }
      },
      "oneOf": [
        { "properties": { "sizeSystem": { "type": "string" }, "sizeLabel": { "type": "string" } } },
        { "properties": { "sizeSystem": { "type": "null" }, "sizeLabel": { "type": "null" } } }
      ]
    },
    "image": {
      "type": "object", "additionalProperties": false,
      "required": ["storageKey", "colorCode", "altText", "displayOrder", "isPrimary"],
      "properties": {
        "storageKey": { "$ref": "#/$defs/storageKey" },
        "colorCode": { "anyOf": [ { "$ref": "#/$defs/code" }, { "type": "null" } ] },
        "altText": { "allOf": [ { "$ref": "#/$defs/text" }, { "type": "string", "maxLength": 200 } ] },
        "displayOrder": { "$ref": "#/$defs/order" },
        "isPrimary": { "type": "boolean" }
      }
    },
    "product": {
      "type": "object", "additionalProperties": false,
      "required": ["slug", "primaryCategorySlug", "additionalCategorySlugs", "nameHe", "descriptionHe", "attributes", "isActive", "variants", "images"],
      "properties": {
        "slug": { "$ref": "#/$defs/slug" },
        "primaryCategorySlug": { "$ref": "#/$defs/slug" },
        "additionalCategorySlugs": {
          "anyOf": [ { "type": "array", "minItems": 1, "uniqueItems": true, "items": { "$ref": "#/$defs/slug" } }, { "type": "null" } ]
        },
        "nameHe": { "allOf": [ { "$ref": "#/$defs/text" }, { "type": "string", "maxLength": 200 } ] },
        "descriptionHe": { "allOf": [ { "$ref": "#/$defs/text" }, { "type": "string", "maxLength": 4000 } ] },
        "attributes": {
          "type": "object",
          "propertyNames": { "$ref": "#/$defs/code" },
          "additionalProperties": { "$ref": "#/$defs/attributeValue" }
        },
        "isActive": { "type": "boolean" },
        "variants": { "type": "array", "minItems": 1, "items": { "$ref": "#/$defs/variant" } },
        "images": { "type": "array", "minItems": 1, "items": { "$ref": "#/$defs/image" } }
      }
    }
  }
}
```

**הערות:**
- **ה-Schema מחמיר מהקוד בכוונה:**
  - כל השדות `required`.
  - `variants` ו-`images` ≥1.
  - תוויות מידה באותיות גדולות וספרות בלבד.
  - משפחות צבע סגורות.
  - יחידות קנוניות.
- **מה ה-Schema מתיר והוולידטור מצמצם:**
  - `images` מתיר כמה פריטים, ו-I-01 דורש בדיוק אחד.
  - `colorCode: null` מותר, ו-B-13 אוסר אותו.
- **`multipleOf: 0.01` הוסר:** הוא נכשל במאמתים על ערכים כמו 249.90 בגלל דיוק float. בדיקת "2 ספרות" נעשית ב-S-06.
- **Schema ייעודי ל-`attributes`:** 💡 אפשר לייצר מה-registry Schema שמאמת גם את `products[].attributes`. A-01–A-03 עושים זאת בכל מקרה.

---

## 13. דוגמאות מלאות ותקינות

**סטטוס הבדיקה:**
- כל בלוק JSON כאן עבר פענוח.
- הקובץ המלא (registry מקוצר + 7 המוצרים) עבר אימות מול ה-Schema של §12.3 במאמת draft 2020-12.
- הוא נבדק גם מול מוסכמות ה-SKU וה-storageKey, מול שיוכי המאפיינים וערכיהם, ומול הכללים B-06, B-07 ו-V-08 (סקריפט בדיקה זמני, מחוץ למאגר).
- הדוגמאות **לא יובאו** בפועל, כי `kids_eu` עדיין לא קיים 🟡.

### 13.1 מקטע registry (מקוצר)

```json
{
  "formatVersion": 1,
  "colors": [
    { "code": "white", "nameHe": "לבן", "colorFamily": "white", "hexCode": "#FFFFFF" },
    { "code": "off_white", "nameHe": "אוף-וייט", "colorFamily": "white", "hexCode": "#F5F3EE" },
    { "code": "lilac", "nameHe": "לילך", "colorFamily": "purple", "hexCode": "#C8A2C8" }
  ],
  "sizes": [
    { "sizeSystem": "footwear_eu", "label": "38", "sortOrder": 380 },
    { "sizeSystem": "clothing_alpha", "label": "XXL", "sortOrder": 60 },
    { "sizeSystem": "clothing_eu", "label": "38", "sortOrder": 380 },
    { "sizeSystem": "kids_eu", "label": "116", "sortOrder": 116 }
  ],
  "attributeDefinitions": [
    {
      "key": "waterproof", "labelHe": "עמיד למים",
      "description": "Fully waterproof: keeps water out in heavy rain and puddles (sealed seams). Stronger than water_resistant.",
      "dataType": "boolean", "allowedValues": null, "unit": null,
      "synonyms": ["אטום למים", "waterproof"], "isFilterable": true, "isSearchable": true
    },
    {
      "key": "capacity_liters", "labelHe": "נפח", "description": "Internal volume in liters.",
      "dataType": "decimal", "allowedValues": null, "unit": "l",
      "synonyms": ["קיבולת", "capacity"], "isFilterable": true, "isSearchable": true
    },
    {
      "key": "neckline", "labelHe": "צווארון",
      "description": "Neckline shape: crew = round and close to the neck; high = rises above the collarbone (mock or turtle); collared = shirt collar; v_neck; boat = wide and shallow; square.",
      "dataType": "enum",
      "allowedValues": [
        { "value": "crew", "labelHe": "עגול" }, { "value": "high", "labelHe": "גבוה" },
        { "value": "collared", "labelHe": "צווארון חולצה" }, { "value": "v_neck", "labelHe": "בצורת V" },
        { "value": "boat", "labelHe": "סירה" }, { "value": "square", "labelHe": "מרובע" }
      ],
      "unit": null, "synonyms": ["קו צוואר", "neckline"], "isFilterable": true, "isSearchable": true
    },
    {
      "key": "target_audience", "labelHe": "מיועד ל",
      "description": "Who the product is designed for. Unisex adults = women+men; unisex kids = girls+boys. Adult and kid audiences are never combined on sized products.",
      "dataType": "enum_list",
      "allowedValues": [
        { "value": "women", "labelHe": "נשים" }, { "value": "men", "labelHe": "גברים" },
        { "value": "girls", "labelHe": "בנות" }, { "value": "boys", "labelHe": "בנים" }
      ],
      "unit": null, "synonyms": ["קהל יעד", "for"], "isFilterable": true, "isSearchable": true
    }
  ],
  "categories": [
    {
      "slug": "footwear", "parentSlug": null, "nameHe": "הנעלה", "descriptionHe": null,
      "displayOrder": 20, "isActive": true, "allowedSizeSystems": ["footwear_eu"],
      "attributes": [
        { "key": "brand", "isRequired": true, "displayOrder": 1 },
        { "key": "target_audience", "isRequired": true, "displayOrder": 2 },
        { "key": "material", "isRequired": true, "displayOrder": 3 },
        { "key": "waterproof", "isRequired": false, "displayOrder": 18 }
      ]
    },
    {
      "slug": "sneakers", "parentSlug": "footwear", "nameHe": "נעלי ספורט וסניקרס", "descriptionHe": null,
      "displayOrder": 10, "isActive": true, "allowedSizeSystems": null, "attributes": null
    },
    {
      "slug": "casual-sneakers", "parentSlug": "sneakers", "nameHe": "סניקרס יומיומיות", "descriptionHe": null,
      "displayOrder": 10, "isActive": true, "allowedSizeSystems": null, "attributes": null
    },
    {
      "slug": "collections", "parentSlug": null, "nameHe": "קולקציות", "descriptionHe": null,
      "displayOrder": 90, "isActive": true, "allowedSizeSystems": [], "attributes": null
    },
    {
      "slug": "archive", "parentSlug": "collections", "nameHe": "ארכיון קולקציות", "descriptionHe": null,
      "displayOrder": 90, "isActive": false, "allowedSizeSystems": null, "attributes": null
    }
  ],
  "products": []
}
```

### 13.2 מוצרים (ערכי `products[]` בקובץ מוצרים)

```json
[
  {
    "slug": "kalia-floral-midi-dress",
    "primaryCategorySlug": "dresses",
    "additionalCategorySlugs": ["events"],
    "nameHe": "שמלת מידי פרחונית בשרוול 3/4",
    "descriptionHe": "שמלת מידי בגזרה רגילה מכותנה קלה ונושמת, עם צווארון עגול, שרוול 3/4 והדפס פרחוני עדין. הבד אטום, והאורך מגיע אל מתחת לברך. מתאימה ליום יום ולאירועים משפחתיים באביב ובקיץ.",
    "attributes": {
      "brand": "kalia", "target_audience": ["women"], "material": "cotton", "fit": "regular",
      "pattern": "floral", "style": ["classic", "modest"], "season": ["spring", "summer"],
      "intended_use": ["everyday", "events"], "fabric_weight": "light", "stretch": false,
      "sleeve_length": "three_quarter", "neckline": "crew", "sheer": false,
      "garment_length": "midi", "lining": false,
      "care_instructions": "כביסה במכונה ב-30 מעלות, ייבוש בתלייה"
    },
    "isActive": true,
    "variants": [
      { "sku": "W-DRS-0001-NVY-38", "colorCode": "navy", "sizeSystem": "clothing_eu", "sizeLabel": "38", "price": 319.90, "salePrice": null, "stockQuantity": 6, "isActive": true },
      { "sku": "W-DRS-0001-NVY-40", "colorCode": "navy", "sizeSystem": "clothing_eu", "sizeLabel": "40", "price": 319.90, "salePrice": null, "stockQuantity": 2, "isActive": true },
      { "sku": "W-DRS-0001-NVY-42", "colorCode": "navy", "sizeSystem": "clothing_eu", "sizeLabel": "42", "price": 319.90, "salePrice": null, "stockQuantity": 0, "isActive": true },
      { "sku": "W-DRS-0001-LPK-38", "colorCode": "light_pink", "sizeSystem": "clothing_eu", "sizeLabel": "38", "price": 319.90, "salePrice": 259.90, "stockQuantity": 4, "isActive": true },
      { "sku": "W-DRS-0001-LPK-40", "colorCode": "light_pink", "sizeSystem": "clothing_eu", "sizeLabel": "40", "price": 319.90, "salePrice": 259.90, "stockQuantity": 1, "isActive": true }
    ],
    "images": [
      { "storageKey": "catalog/products/kalia-floral-midi-dress/00-front-navy.webp", "colorCode": "navy", "altText": "שמלת מידי פרחונית בכחול נייבי, מבט מלפנים", "displayOrder": 0, "isPrimary": true }
    ]
  },
  {
    "slug": "sela-classic-oxford-shirt",
    "primaryCategorySlug": "shirts-blouses",
    "additionalCategorySlugs": null,
    "nameHe": "חולצת אוקספורד מכופתרת לגברים",
    "descriptionHe": "חולצה מכופתרת מכותנת אוקספורד בגזרה רגילה, עם צווארון חולצה ושרוול ארוך. בד בעובי בינוני שמחזיק צורה לאורך יום עבודה, ומתאים גם לאירועים. נלבשת בתוך המכנסיים עם חגורה, או מחוץ להם עם מכנסי צ'ינו.",
    "attributes": {
      "brand": "sela_classic", "target_audience": ["men"], "material": "cotton", "fit": "regular",
      "pattern": "solid", "style": ["classic"], "season": ["all_season"], "intended_use": ["work", "events"],
      "fabric_weight": "medium", "stretch": false, "sleeve_length": "long", "neckline": "collared", "sheer": false
    },
    "isActive": true,
    "variants": [
      { "sku": "M-SHR-0001-WHT-M", "colorCode": "white", "sizeSystem": "clothing_alpha", "sizeLabel": "M", "price": 279.90, "salePrice": null, "stockQuantity": 12, "isActive": true },
      { "sku": "M-SHR-0001-WHT-L", "colorCode": "white", "sizeSystem": "clothing_alpha", "sizeLabel": "L", "price": 279.90, "salePrice": null, "stockQuantity": 9, "isActive": true },
      { "sku": "M-SHR-0001-LBL-L", "colorCode": "light_blue", "sizeSystem": "clothing_alpha", "sizeLabel": "L", "price": 279.90, "salePrice": null, "stockQuantity": 4, "isActive": true },
      { "sku": "M-SHR-0001-LBL-XXL", "colorCode": "light_blue", "sizeSystem": "clothing_alpha", "sizeLabel": "XXL", "price": 299.90, "salePrice": null, "stockQuantity": 1, "isActive": true }
    ],
    "images": [
      { "storageKey": "catalog/products/sela-classic-oxford-shirt/00-front-white.webp", "colorCode": "white", "altText": "חולצת אוקספורד לבנה, מבט מלפנים", "displayOrder": 0, "isPrimary": true }
    ]
  },
  {
    "slug": "keshet-kids-fleece-hoodie",
    "primaryCategorySlug": "sweatshirts",
    "additionalCategorySlugs": ["back-to-school", "winter-essentials"],
    "nameHe": "קפוצ'ון פליז עם כיס קנגורו",
    "descriptionHe": "סווטשירט קפוצ'ון רך מפליז בגזרה רפויה, עם כיס קנגורו ושרוול ארוך. חם ונעים לימי סתיו וחורף, ליום יום ולבית הספר. הברדס מרופד מבפנים, והגומי בשרוולים ובשוליים שומר על החום.",
    "attributes": {
      "brand": "keshet_kids", "target_audience": ["girls"], "material": "fleece", "fit": "relaxed",
      "pattern": "solid", "style": ["casual"], "season": ["autumn", "winter"], "intended_use": ["everyday", "school"],
      "fabric_weight": "heavy", "sleeve_length": "long", "sheer": false, "hood": true, "warmth_level": "warm"
    },
    "isActive": true,
    "variants": [
      { "sku": "K-SWT-0001-LLC-116", "colorCode": "lilac", "sizeSystem": "kids_eu", "sizeLabel": "116", "price": 89.90, "salePrice": null, "stockQuantity": 8, "isActive": true },
      { "sku": "K-SWT-0001-LLC-122", "colorCode": "lilac", "sizeSystem": "kids_eu", "sizeLabel": "122", "price": 89.90, "salePrice": null, "stockQuantity": 0, "isActive": true },
      { "sku": "K-SWT-0001-LLC-128", "colorCode": "lilac", "sizeSystem": "kids_eu", "sizeLabel": "128", "price": 89.90, "salePrice": null, "stockQuantity": 5, "isActive": true },
      { "sku": "K-SWT-0001-GRY-122", "colorCode": "gray", "sizeSystem": "kids_eu", "sizeLabel": "122", "price": 89.90, "salePrice": 69.90, "stockQuantity": 3, "isActive": true },
      { "sku": "K-SWT-0001-GRY-128", "colorCode": "gray", "sizeSystem": "kids_eu", "sizeLabel": "128", "price": 89.90, "salePrice": 69.90, "stockQuantity": 2, "isActive": true }
    ],
    "images": [
      { "storageKey": "catalog/products/keshet-kids-fleece-hoodie/00-front-lilac.webp", "colorCode": "lilac", "altText": "קפוצ'ון פליז בצבע לילך, מבט מלפנים", "displayOrder": 0, "isPrimary": true }
    ]
  },
  {
    "slug": "stride-lab-court-leather-sneaker",
    "primaryCategorySlug": "casual-sneakers",
    "additionalCategorySlugs": null,
    "nameHe": "סניקרס עור נקיות לנשים",
    "descriptionHe": "סניקרס יומיומיות בעיצוב נקי ללא הדפסים, מעור חלק עם סוליית גומי, ריפוד בינוני ושרוכים. נוחות להליכה עירונית לאורך כל היום, ומשתלבות עם מכנסיים, חצאיות ושמלות.",
    "attributes": {
      "brand": "stride_lab", "target_audience": ["women"], "material": "leather", "closure_type": "laces",
      "sole_material": "rubber", "cushioning": "moderate", "outsole_grip": "standard", "shoe_width": "regular",
      "breathable": false, "waterproof": false, "heel_height_cm": 3, "weight_g": 340,
      "style": ["casual", "minimalist"], "season": ["all_season"], "intended_use": ["everyday"],
      "care_instructions": "ניגוב במטלית לחה, ללא מכונת כביסה"
    },
    "isActive": true,
    "variants": [
      { "sku": "F-SNK-0001-WHT-37", "colorCode": "white", "sizeSystem": "footwear_eu", "sizeLabel": "37", "price": 349.90, "salePrice": 279.90, "stockQuantity": 3, "isActive": true },
      { "sku": "F-SNK-0001-WHT-38", "colorCode": "white", "sizeSystem": "footwear_eu", "sizeLabel": "38", "price": 349.90, "salePrice": 279.90, "stockQuantity": 4, "isActive": true },
      { "sku": "F-SNK-0001-WHT-39", "colorCode": "white", "sizeSystem": "footwear_eu", "sizeLabel": "39", "price": 349.90, "salePrice": 279.90, "stockQuantity": 0, "isActive": true },
      { "sku": "F-SNK-0001-OWH-38", "colorCode": "off_white", "sizeSystem": "footwear_eu", "sizeLabel": "38", "price": 349.90, "salePrice": null, "stockQuantity": 0, "isActive": true },
      { "sku": "F-SNK-0001-OWH-39", "colorCode": "off_white", "sizeSystem": "footwear_eu", "sizeLabel": "39", "price": 349.90, "salePrice": null, "stockQuantity": 2, "isActive": true }
    ],
    "images": [
      { "storageKey": "catalog/products/stride-lab-court-leather-sneaker/00-three_quarter-white.webp", "colorCode": "white", "altText": "סניקרס עור לבנות, מבט צד קדמי", "displayOrder": 0, "isPrimary": true }
    ]
  },
  {
    "slug": "keshet-kids-canvas-sneaker",
    "primaryCategorySlug": "casual-sneakers",
    "additionalCategorySlugs": ["back-to-school"],
    "nameHe": "סניקרס קנבס לנערות",
    "descriptionHe": "סניקרס קלות מקנבס עם סוליית גומי ושרוכים, ובד נושם לימים חמים. מידות נוער, לבית הספר וליום יום באביב, בקיץ ובסתיו. מדרס פנימי רך ותפרים כפולים לעמידות בשימוש יומיומי.",
    "attributes": {
      "brand": "keshet_kids", "target_audience": ["girls"], "material": "canvas", "closure_type": "laces",
      "sole_material": "rubber", "cushioning": "moderate", "breathable": true, "heel_height_cm": 2,
      "style": ["casual", "sporty"], "season": ["spring", "summer", "autumn"], "intended_use": ["everyday", "school"]
    },
    "isActive": true,
    "variants": [
      { "sku": "F-SNK-0002-LLC-36", "colorCode": "lilac", "sizeSystem": "footwear_eu", "sizeLabel": "36", "price": 179.90, "salePrice": null, "stockQuantity": 5, "isActive": true },
      { "sku": "F-SNK-0002-LLC-37", "colorCode": "lilac", "sizeSystem": "footwear_eu", "sizeLabel": "37", "price": 179.90, "salePrice": null, "stockQuantity": 3, "isActive": true },
      { "sku": "F-SNK-0002-LLC-38", "colorCode": "lilac", "sizeSystem": "footwear_eu", "sizeLabel": "38", "price": 179.90, "salePrice": null, "stockQuantity": 2, "isActive": true },
      { "sku": "F-SNK-0002-NVY-38", "colorCode": "navy", "sizeSystem": "footwear_eu", "sizeLabel": "38", "price": 179.90, "salePrice": null, "stockQuantity": 6, "isActive": true },
      { "sku": "F-SNK-0002-NVY-39", "colorCode": "navy", "sizeSystem": "footwear_eu", "sizeLabel": "39", "price": 179.90, "salePrice": null, "stockQuantity": 1, "isActive": true }
    ],
    "images": [
      { "storageKey": "catalog/products/keshet-kids-canvas-sneaker/00-three_quarter-lilac.webp", "colorCode": "lilac", "altText": "סניקרס קנבס בצבע לילך, מבט צד קדמי", "displayOrder": 0, "isPrimary": true }
    ]
  },
  {
    "slug": "tavor-works-commuter-laptop-backpack",
    "primaryCategorySlug": "backpacks",
    "additionalCategorySlugs": ["laptop-bags", "travel"],
    "nameHe": "תיק גב לעבודה עם תא למחשב",
    "descriptionHe": "תיק גב עירוני עם תא מרופד למחשב נייד עד 15.6 אינץ', כיס קדמי מאורגן ורצועות גב מרופדות ומתכווננות. הבד דוחה מים ומתאים לנסיעות יומיות ולטיסות קצרות. רצועה אחורית מאפשרת להשחיל את התיק על ידית מזוודה.",
    "attributes": {
      "brand": "tavor_works", "target_audience": ["women", "men"], "material": "nylon", "pattern": "solid",
      "style": ["minimalist"], "intended_use": ["work", "travel"], "closure_type": "zipper", "compartments": 3,
      "waterproof": false, "water_resistant": true, "adjustable_straps": true,
      "height_cm": 45, "width_cm": 30, "depth_cm": 14, "weight_g": 780,
      "capacity_liters": 22, "laptop_compartment": true, "max_laptop_inches": 15.6
    },
    "isActive": true,
    "variants": [
      { "sku": "B-BPK-0001-BLK", "colorCode": "black", "sizeSystem": null, "sizeLabel": null, "price": 279.90, "salePrice": null, "stockQuantity": 15, "isActive": true },
      { "sku": "B-BPK-0001-CHR", "colorCode": "charcoal", "sizeSystem": null, "sizeLabel": null, "price": 279.90, "salePrice": 229.90, "stockQuantity": 2, "isActive": true }
    ],
    "images": [
      { "storageKey": "catalog/products/tavor-works-commuter-laptop-backpack/00-front-black.webp", "colorCode": "black", "altText": "תיק גב שחור לעבודה, מבט מלפנים", "displayOrder": 0, "isPrimary": true }
    ]
  },
  {
    "slug": "gefen-leather-bifold-wallet",
    "primaryCategorySlug": "wallets",
    "additionalCategorySlugs": null,
    "nameHe": "ארנק עור מתקפל",
    "descriptionHe": "ארנק מתקפל מעור מלא עם שמונה תאים לכרטיסים, תא לשטרות ותא למטבעות. דק מספיק לכיס מכנסיים, ומתאים לשימוש יומיומי ולמתנה. התפרים בגימור יד, והעור מתרכך ומקבל גוון עמוק יותר עם הזמן.",
    "attributes": {
      "brand": "gefen_leather", "target_audience": ["women", "men"], "material": "leather",
      "pattern": "solid", "style": ["classic"], "compartments": 2, "card_slots": 8,
      "height_cm": 9.5, "width_cm": 11.5, "care_instructions": "ניגוב במטלית יבשה, הרחקה ממים"
    },
    "isActive": true,
    "variants": [
      { "sku": "A-WLT-0001-BLK", "colorCode": "black", "sizeSystem": null, "sizeLabel": null, "price": 289.00, "salePrice": null, "stockQuantity": 7, "isActive": true },
      { "sku": "A-WLT-0001-CGN", "colorCode": "cognac", "sizeSystem": null, "sizeLabel": null, "price": 289.00, "salePrice": null, "stockQuantity": 0, "isActive": true }
    ],
    "images": [
      { "storageKey": "catalog/products/gefen-leather-bifold-wallet/00-front-black.webp", "colorCode": "black", "altText": "ארנק עור מתקפל שחור, מבט מלפנים", "displayOrder": 0, "isPrimary": true }
    ]
  }
]
```

**מה הדוגמאות מדגימות:**

| נושא | איפה |
|---|---|
| `modest` שעומד בכל התנאים (שרוול 3/4, צווארון עגול, לא שקוף, מידי, גזרה רגילה) | השמלה |
| `clothing_eu`, ‏`clothing_alpha`, ‏`kids_eu`, ‏`footwear_eu`, ושורה ללא מידה | שמלה, חולצה, קפוצ'ון, סניקרס, תיק |
| מבצע ברמת צבע שלם | שמלה (LPK), קפוצ'ון (GRY), סניקרס (WHT), תיק (CHR) |
| עומד בתנאי "≤300" **רק בזכות מבצע** (349.90 → 279.90) | סניקרס הנשים (פיקסצ'ר F01) |
| נעלי ילדות במידה 38 שאינן לבנות | סניקרס הקנבס (פיקסצ'ר F02) |
| תוספת מחיר ל-XXL (+20 ₪, ‏7%) | החולצה |
| מלאי 0 לצד מלאי חיובי; צבע שכולו אזל | כולם; הארנק (CGN) |
| `false` מפורש מול השמטה | `waterproof: false` בסניקרס; ‏`water_resistant` הושמט שם |
| `off_white` מול `white` | הסניקרס |
| יוניסקס מבוגרים (U) מחוץ לביגוד: ‏D נשאר B או A | התיק, הארנק |
| `compartments` מול `card_slots` | הארנק |
| יחידות קנוניות (`max_laptop_inches: 15.6`, ‏`capacity_liters: 22`) | התיק |
| שתי קולקציות | הקפוצ'ון |
| קטגוריית מוצר נוספת (`laptop-bags`) לצד קולקציה. המאפיינים עדיין לפי `backpacks` | התיק |
| שם ותיאור בלי צבע, מחיר או מלאי. הצבע מופיע רק ב-`altText` | כולם |

---

## 14. תמונות

### 14.1 תהליך בשלבים

| שלב | היקף | יעד | שער מעבר |
|---|---|---|---|
| **ניסיון** | 10 תמונות: 8 ראשיות + 2 צבע | בחירת ספק ומודל, קיבוע תבנית הפרומפט (`promptTemplateVersion`), מדידת עלות לתמונה | ≥8/10 עוברות בקרה בניסיון הראשון או השני; שתי תמונות הצבע שומרות על צורת הדגם; **אישור שלך לעלות הכוללת** לפני שלב 2 |
| **ראשיות** | 300 (`stage: primary`) | התמונה הראשית של כל מוצר | כל 300 `approved` → מותר לייבא את הקטלוג (I-07) |
| **צבע** | כ-450 (`stage: color`) | תמונה לכל צבע נוסף, עם reference לראשית | כל התמונות `approved` → ‏`attach-images` (§14.5) |

**שמונה התמונות הראשיות בניסיון** מכסות סוגים שונים:
- שמלה
- חולצה מכופתרת
- קפוצ'ון ילדים
- סניקרס
- סנדל
- תיק גב
- תיק יד
- משקפי שמש

**שתי תמונות הצבע בניסיון** הן של הסניקרס ושל תיק הגב.

**אין יצירת תמונות ואין שימוש בשירות בתשלום ללא אישור מפורש.**

### 14.2 `images_manifest.json`

```json
{
  "manifestVersion": 2,
  "catalogFormatVersion": 1,
  "promptTemplateVersion": "pt-1",
  "trialStorageKeys": [
    "catalog/products/stride-lab-court-leather-sneaker/00-three_quarter-white.webp",
    "catalog/products/stride-lab-court-leather-sneaker/01-three_quarter-off_white.webp"
  ],
  "defaults": {
    "format": "webp",
    "width": 1200,
    "height": 1500,
    "aspectRatio": "4:5",
    "quality": 82,
    "maxFileKb": 300,
    "background": "seamless light warm-gray studio background (#F2F1EE), soft even shadow",
    "lighting": "soft diffused studio lighting, no harsh reflections",
    "styleNotes": "professional e-commerce packshot, product only, centered, true-to-life color",
    "negative": "people, models, visible mannequins, hands, faces, text, letters, logos, brand marks, watermarks, price tags, props, busy background"
  },
  "images": [
    {
      "storageKey": "catalog/products/stride-lab-court-leather-sneaker/00-three_quarter-white.webp",
      "productSlug": "stride-lab-court-leather-sneaker",
      "stage": "primary",
      "colorCode": "white",
      "isPrimary": true,
      "displayOrder": 0,
      "altText": "סניקרס עור לבנות, מבט צד קדמי",
      "view": "three_quarter",
      "aspectRatio": "4:5",
      "width": 1200,
      "height": 1500,
      "visualSpec": {
        "productType": "low-top casual leather sneaker, single shoe",
        "colorName": "white",
        "colorHex": "#FFFFFF",
        "material": "smooth leather upper, rubber cupsole",
        "pattern": "solid",
        "requiredFeatures": ["white laces", "visible stitching on toe cap", "flat rubber sole about 3 cm"],
        "forbiddenFeatures": ["any logo or stripes on the side", "colored accents"]
      },
      "prompt": "Professional e-commerce packshot of a single low-top white smooth-leather casual sneaker, three-quarter front view, white laces, minimal clean design without any logo, flat rubber sole about 3 cm, on a seamless light warm-gray studio background, soft diffused light, true-to-life color.",
      "referenceStorageKey": null,
      "seed": 12001
    },
    {
      "storageKey": "catalog/products/stride-lab-court-leather-sneaker/01-three_quarter-off_white.webp",
      "productSlug": "stride-lab-court-leather-sneaker",
      "stage": "color",
      "colorCode": "off_white",
      "isPrimary": false,
      "displayOrder": 1,
      "altText": "סניקרס עור באוף-וייט, מבט צד קדמי",
      "view": "three_quarter",
      "aspectRatio": "4:5",
      "width": 1200,
      "height": 1500,
      "visualSpec": {
        "productType": "low-top casual leather sneaker, single shoe",
        "colorName": "off-white",
        "colorHex": "#F5F3EE",
        "material": "smooth leather upper, rubber cupsole",
        "pattern": "solid",
        "requiredFeatures": ["same shape and stitching as the reference image", "off-white laces", "flat rubber sole about 3 cm"],
        "forbiddenFeatures": ["any logo or stripes on the side", "colored accents", "pure white upper"]
      },
      "prompt": "Same sneaker as the reference image, identical shape, stitching and sole, recolored to off-white (#F5F3EE) smooth leather with off-white laces, three-quarter front view, seamless light warm-gray studio background, soft diffused light, true-to-life color.",
      "referenceStorageKey": "catalog/products/stride-lab-court-leather-sneaker/00-three_quarter-white.webp",
      "seed": 12001
    }
  ]
}
```

| שדה | חובה | כלל |
|---|---|---|
| `storageKey`, `productSlug`, `colorCode`, `isPrimary`, `displayOrder`, `altText` | כן | **זהים** לרשומה המתאימה בקטלוג (`stage: primary`) או ב-attachments (`stage: color`) (I-06) |
| `stage` | כן | ‏`primary`: בדיוק אחת למוצר, ‏`isPrimary: true`, ‏`displayOrder: 0`. ‏`color`: ‏`isPrimary: false`, ‏`displayOrder` ≥1 |
| `trialStorageKeys` | כן | 10 מפתחות קיימים: 8 עם `stage: primary` ו-2 עם `stage: color` |
| `view` | כן | §11.3 |
| `aspectRatio`, `width`, `height` | כן | ‏4:5, ‏1200×1500 |
| `visualSpec` | כן | ‏`colorName` ו-`colorHex` מהמילון (§7); ‏`pattern` מהמאפיין של המוצר; השאר מה-brief (§14.4) |
| `prompt` | כן | באנגלית; נבנה מתבנית לפי `promptTemplateVersion`; ללא שם מותג |
| `referenceStorageKey` | כן | ‏`null` בשלב primary; **חובה** בשלב color, ושווה לתמונה הראשית של אותו מוצר |
| `seed` | כן | integer או null |

### 14.3 `images_state.json`

```json
{
  "stateVersion": 1,
  "images": {
    "catalog/products/stride-lab-court-leather-sneaker/00-three_quarter-white.webp": {
      "specHash": "sha256:4f3c2a…",
      "status": "approved",
      "attempts": 2,
      "provider": "to-be-selected",
      "model": "to-be-selected",
      "seed": 12002,
      "approvedBy": "human",
      "updatedAt": "2026-12-15T10:20:00Z",
      "qaNotes": "first attempt rejected: visible side stripe"
    }
  }
}
```

**שדות ומחזור חיים:**
- **`specHash`:** ‏SHA-256 על `visualSpec`, `prompt`, `view`, `width`, `height`, `referenceStorageKey` ו-`promptTemplateVersion`. הצנרת מחשבת אותו, לא ה-LLM.
- **סטטוסים:** ‏`pending` → `generated` → `approved` או `rejected`; ‏`failed` אחרי 3 ניסיונות.
- **שינוי ב-spec:** ‏`specHash` משתנה, והתמונה חוזרת ל-`pending`.
- **מניעת כפילות:** מדלגים כשהקובץ קיים, ה-hash זהה והסטטוס `approved` או `generated`.
- **כתיבה אטומית:** קובץ זמני ואז rename. ריצה חוזרת ממשיכה מ-`pending` ומ-`failed`.
- **המרה:** פלט הספק → WebP באיכות 82, ‏1200×1500, הסרת metadata, ‏≤300KB.
- **בקרה אוטומטית:**
  - פענוח, מימדים, גודל.
  - תמונה לא ריקה.
  - שוליים בהירים.
  - מודל vision עונה על שאלות סגורות מול `visualSpec`: סוג, צבע, היעדר אנשים, טקסט ולוגו.
- **בקרה אנושית:** כל הראשיות, ודגימה של כ-10% מתמונות הצבע.

### 14.4 `image-briefs-{batch}.json` (פלט ה-LLM לצד המוצרים)

```json
{
  "formatVersion": 1,
  "briefs": [
    {
      "productSlug": "stride-lab-court-leather-sneaker",
      "productTypeEn": "low-top casual leather sneaker, single shoe",
      "materialEn": "smooth leather upper, rubber cupsole",
      "requiredFeatures": ["visible stitching on toe cap", "flat rubber sole about 3 cm", "laces in the upper color"],
      "forbiddenFeatures": ["any logo or stripes on the side", "colored accents"]
    }
  ]
}
```

**כללים:**
- בדיוק brief אחד לכל מוצר בקובץ המוצרים המקביל.
- ‏`requiredFeatures` ו-`forbiddenFeatures`: ‏1–6 פריטים כל אחד.
- התכונות חייבות להתאים למאפייני המוצר. למשל: בלי ברדס כש-`hood: false`, ושרוול ארוך כש-`sleeve_length: long`. ההתאמה נבדקת בבקרה חזותית.
- **הצבע אינו חלק מה-brief.** הוא מוזרק לכל תמונה מהמילון, כדי שאותו brief ישמש את כל הצבעים.

### 14.5 `image-attachments.json` (תמונות צבע אחרי הייבוא)

```json
{
  "formatVersion": 1,
  "attachments": [
    {
      "productSlug": "stride-lab-court-leather-sneaker",
      "storageKey": "catalog/products/stride-lab-court-leather-sneaker/01-three_quarter-off_white.webp",
      "colorCode": "off_white",
      "altText": "סניקרס עור באוף-וייט, מבט צד קדמי",
      "displayOrder": 1,
      "isPrimary": false
    },
    {
      "productSlug": "kalia-floral-midi-dress",
      "storageKey": "catalog/products/kalia-floral-midi-dress/01-front-light_pink.webp",
      "colorCode": "light_pink",
      "altText": "שמלת מידי פרחונית בוורוד בהיר, מבט מלפנים",
      "displayOrder": 1,
      "isPrimary": false
    }
  ]
}
```

**כללים:**
- כל השדות חובה. ‏`isPrimary` תמיד `false`.
- המוצר קיים ב-DB. הצבע שייך לאחד הווריאנטים שלו.
- ‏`displayOrder` ייחודי במוצר, ושווה ל-NN שב-storageKey.
- הקובץ עצמו `approved` במצב התמונות.

**ביצוע:** דרך `ProductService.AddImageAsync` (`ProductService.cs:115`), שכבר אוכף את התאמת הצבע ותמונה ראשית אחת (`CatalogRulesTests.cs:135-137`). ✅
- **אידמפוטנטיות:** storageKey שכבר קיים עם נתונים זהים מדולג. קיים עם נתונים שונים = שגיאה.
- הפקודה עצמה 🔧.

**למה לא לכלול את כל התמונות בקטלוג:**
- הקטלוג ניתן לייבוא ולפיתוח Phase 3 ברגע ש-300 הראשיות אושרו.
- תמונת צבע שתיכשל לא תחסום את הייבוא.
- שינוי בתמונה לא ידרוש לייבא מחדש מוצר (הייבוא הוא insert-only).

**קניין רוחני:**
- תמונות מקוריות בלבד.
- אין reference מתמונות מסחריות.
- אין שמות מותגים בפרומפט.
- ה-`negative` אוסר לוגו וטקסט.

**הגשת התמונות באתר** (URL מ-storageKey): 🔧 Phase 3. אין היום קוד שבונה URL.

### 14.6 כלל תצוגה: לעולם לא תמונה של צבע אחר

**הבעיה:**
- בין הייבוא הראשוני לסיום שלב הצבע, לרוב המוצרים יש תמונה של צבע אחד בלבד: הצבע של הווריאנט הראשון.
- הצגת התמונה הזו כשהמשתמש ביקש צבע אחר (למשל תמונה של נעל לבנה בתשובה על "נעל שחורה") מטעה.

**הכלל המחייב** (לממשק, לכלי החיפוש ולתשובות העוזר):

| מצב | מה מוצג |
|---|---|
| נבחר או התבקש צבע, וקיימת תמונה עם אותו `colorCode` | התמונה הזו |
| נבחר או התבקש צבע, ואין תמונה בצבע הזה | **placeholder נייטרלי** עם שם הצבע ("תמונה בצבע שחור תתווסף בקרוב"). **לא** התמונה הראשית ולא תמונה של צבע אחר |
| לא נבחר צבע (דף קטגוריה, תוצאה בלי סינון צבע) | התמונה הראשית, עם תווית הצבע שלה ("בתמונה: לבן") וציון שקיימים צבעים נוספים |
| תוצאת חיפוש שהותאמה לפי צבע | התמונה של הצבע שהותאם, לפי אותם כללים |

**מימוש:**
- **הנתונים:** כל תמונה בקטלוג ההדגמה משויכת לצבע (B-13, I-02), ולכן הבחירה דטרמיניסטית. הכלל נאכף כבר בייבוא: תמונה עם צבע שאינו של המוצר נדחית (`Product.cs:156`). ✅
- **התוצאה מ-.NET:** 🔧 Phase 3. כל תוצאה תחזיר את רשימת התמונות עם `colorCode`, ואת `matchedColorCode` כשהחיפוש היה לפי צבע.
  - בחירת התמונה נעשית בפונקציה אחת ב-.NET.
  - Angular והעוזר מקבלים תמונה מוכנה, או סימון שאין תמונה מתאימה.
- **הבדיקות:** 🔧 Phase 3.
  - בדיקת יחידה לפונקציית הבחירה, לכל שורה בטבלה.
  - בדיקת אינטגרציה: מוצר שיש לו רק תמונה לבנה, בחיפוש "שחור", מחזיר placeholder.

---

## 15. הוולידטור

### 15.1 עקרונות

- **אוסף את כל השגיאות.** אין עצירה בשגיאה הראשונה. העצירה היחידה היא קובץ שאינו JSON תקין (S-01), ורק לאותו קובץ.
- **בודק את הקשרים העסקיים, לא רק את המבנה:** הפניות, ייחודיות מול הקובץ ומול ה-DB, קהל↔מידה, מותג↔קטגוריה, modest, מחירים, מבצעים, תמונות מול manifest, וכיסוי.
- **מריץ את כללי ה-Domain הקיימים** על אובייקטים בזיכרון, כדי שלא יהיו שני מימושים לאותו כלל. ממומש כחלק מכלי הייבוא ב-.NET 🔧.
- **שני מצבים:**
  - `--batch`: קובץ מוצרים בודד מול ה-registry. כללי C בודקים רק תקרות, כלומר שאין חריגה מהיעד.
  - `--final`: כל הקבצים יחד. כללי C בודקים את היעדים המדויקים.
- **חומרה:**
  - `error` חוסם ייבוא.
  - `warning` מדווח ואינו חוסם.
  - כל אזהרה ניתנת לסימון כ"מכוונת" ב-`coverage-fixtures.json`, לפי מזהה כלל ו-SKU או slug, כדי שחריגים מתוכננים לא ירעישו.

### 15.2 קטלוג הכללים

**S — מבנה**

| ID | כלל | חומרה |
|---|---|---|
| S-01 | הקובץ UTF-8 ללא BOM, ו-JSON תקין | error |
| S-02 | תואם ל-JSON Schema (§12.3). כל הפרה מדווחת עם נתיב | error |
| S-03 | `formatVersion` = 1 | error |
| S-04 | אורכי טקסט נבדקים אחרי NFC, צמצום רווחים ו-trim | error |
| S-05 | טקסט שאינו מנורמל מראש (רווחים כפולים, צורת Unicode) | warning |
| S-06 | ערכי כסף עם 2 ספרות עשרוניות לכל היותר (בפענוח עשרוני, לא float) | error |
| S-07 | בקובץ מוצרים מערכי ה-registry ריקים; בקובץ registry ‏`products` ריק | error |

**U — ייחודיות** (בתוך הקובץ, בין הקבצים, ומול ה-DB היעד)

| ID | כלל | חומרה |
|---|---|---|
| U-01 | ‏`colors.code` | error |
| U-02 | ‏(`sizeSystem`, `label`) | error |
| U-03 | ‏(`sizeSystem`, `sortOrder`) (בקוד מתגלה רק כ-`duplicate_key` מה-DB) | error |
| U-04 | ‏`attributeDefinitions.key` | error |
| U-05 | ‏`categories.slug` | error |
| U-06 | ‏`products.slug` | error |
| U-07 | ‏`variants.sku` בכל הקטלוג | error |
| U-08 | ‏`storageKey` בקטלוג, ב-attachments וב-manifest | error |
| U-09 | קוד דגם (`D-TTT-NNNN`) משותף לכל וריאנטי המוצר וייחודי בין מוצרים | error |
| U-10 | ‏(צבע, מידה) ייחודי במוצר | error |
| U-11 | מול ה-DB: מוצר מהקובץ שקיים ב-DB → אם **כל** מוצרי הקובץ קיימים, הקובץ מדולג (info); קיום חלקי = error | error |
| U-12 | מול ה-DB: ה-registry ב-DB **זהה** לקובץ, כולל ערכים, יחידות, שיוכים ו-`isActive`. הייבוא אינו מעדכן (`CatalogImportService.cs:58,67`) | error |
| U-13 | ‏`nameHe` כפול בין מוצרים | warning |
| U-14 | ‏`skuAbbr` ייחודי במילון; `general` אינו קוד צבע | error |

**R — הפניות ומבנה העץ**

| ID | כלל | חומרה |
|---|---|---|
| R-01 | ‏`parentSlug` קיים ומופיע מוקדם יותר | error |
| R-02 | אין מעגלים בעץ | error |
| R-03 | ‏`primaryCategorySlug` הוא עלה עם קוד SKU (§3), פעיל, ולא תחת `collections` | error |
| R-04 | ‏`additionalCategorySlugs` קיימים, שונים מהראשית, ללא כפילות; כל אחד הוא קולקציה או עלה מוצר עם קוד SKU (§3.1) | error |
| R-05 | ‏`colorCode` קיים במילון | error |
| R-06 | ‏(`sizeSystem`, `sizeLabel`) קיים | error |
| R-07 | ‏`categories.attributes.key` רשום, ולא משויך פעמיים באותה שרשרת | error |
| R-08 | העץ וה-registry בקובץ זהים ל-§3, ל-§6 ול-§7–§8 (השוואה לקבצי מקור שנוצרו מהמסמך) | error |
| R-09 | קטגוריה נוספת שהיא אב או צאצא של הראשית (מיותרת) | warning |

**A — מאפיינים**

| ID | כלל | חומרה |
|---|---|---|
| A-01 | סוג הערך תואם ל-`dataType` (integer ללא שבר; decimal מספר) | error |
| A-02 | ערך enum הוא **code** מתוך `allowedValues`, ולא label. כולל מותג לא מוכר | error |
| A-03 | ‏enum_list לא ריק, ללא כפילות, וכל ערך מותר | error |
| A-04 | המפתח רשום ומשויך לשרשרת הקטגוריה הראשית | error |
| A-05 | כל מאפייני החובה קיימים, **גם במוצר לא פעיל** (מחמיר מהקוד) | error |
| A-06 | אין `null` | error |
| A-07 | טווחים מספריים ומספר ספרות (§6.1) | error |
| A-08 | מספר ערכים: `style` 1–3, ‏`intended_use` 1–3, ‏`target_audience` 1–2 | error |
| A-09 | ‏`all_season` אינו משולב עם עונות אחרות | error |
| A-10 | ‏`unit` מתוך הרשימה הקנונית (§9) | error |
| A-11 | שמות נרדפים אינם חוזרים בין מאפיינים | warning |
| A-12 | עושר: לפחות 8 מאפיינים לפריט ביגוד ולנעל, ולפחות 6 לתיק ולאביזר | warning |
| A-13 | ‏`care_instructions` ≤200 תווים, בעברית | error |
| A-14 | סדר ערכי enum_list כסדר ה-registry | warning |

**V — וריאנטים ומחירים**

| ID | כלל | חומרה |
|---|---|---|
| V-01 | ≥1 וריאנט; מוצר פעיל עם ≥1 וריאנט פעיל | error |
| V-02 | צורה אחידה: לכולם צבע; לכולם מידה או לאף אחד | error |
| V-03 | מערכת מידות אחת, מותרת בשרשרת הקטגוריה הראשית | error |
| V-04 | ה-SKU שווה למחרוזת שנבנית לפי §11.2 | error |
| V-05 | כללי כסף (>0, ≤ המקסימום) | error |
| V-06 | ‏`salePrice < price` ממש | error |
| V-07 | הנחה 10%–50% (אזהרה מחוץ לטווח); מעל 70% | warning / error |
| V-08 | מחיר בטווח העלה (error); ברצועת רמת המותג (warning); סיומת ‎.90/‎.00 (warning) | error / warning |
| V-09 | פיזור מחיר רגיל במוצר ≤25% | warning |
| V-10 | אותו `salePrice` לכל ה-SKUs של (מוצר, צבע) | warning |
| V-11 | מלאי ≤1000 (error); מלאי >200 (warning) | error / warning |
| V-12 | ≤40 וריאנטים למוצר | warning |
| V-13 | צבע ראשון בווריאנטים = צבע התמונה הראשית | error |
| V-14 | רצף מידות לפי §8 (בלי פערים לא מוסברים) | warning |

**I — תמונות**

| ID | כלל | חומרה |
|---|---|---|
| I-01 | בקובץ מוצרים: בדיוק תמונה אחת, ‏`isPrimary: true`, ‏`displayOrder: 0` | error |
| I-02 | ‏`colorCode` של כל תמונה שייך לווריאנטי המוצר (`Product.cs:156`) | error |
| I-03 | ‏storageKey שווה למחרוזת שנבנית לפי §11.3 | error |
| I-04 | ‏`altText` 1–200 תווים, בעברית | error |
| I-05 | ‏`altText` מזכיר את סוג המוצר ואת שם הצבע (בדיקת טקסט פשוטה) | warning |
| I-06 | התאמה אחד-לאחד: כל תמונה בקטלוג וב-attachments מופיעה במניפסט פעם אחת עם שדות זהים, וכל רשומת מניפסט מופיעה פעם אחת בקטלוג או ב-attachments | error |
| I-07 | לפני ייבוא: הקובץ של כל תמונה בקובץ המיובא קיים, `approved`, וה-`specHash` עדכני. הדגל `--allow-pending-images` מוריד לאזהרה | error |
| I-08 | ב-attachments: ‏`isPrimary: false`; ‏`displayOrder` ייחודי במוצר ושווה ל-NN; הצבע שייך לווריאנטים | error |
| I-09 | כיסוי צבעים: לכל צבע של מוצר יש בדיוק תמונה אחת (ראשית או attachment). warning עד סוף שלב הצבע, error ב-`--final --images-complete` | warning / error |
| I-10 | קובץ התמונה: ‏WebP, ‏1200×1500, ‏≤300KB | error |
| I-11 | ‏`trialStorageKeys`: עשרה, 8 primary + 2 color | error |

**B — כללים עסקיים**

| ID | כלל | חומרה |
|---|---|---|
| B-01 | ‏`colorFamily` מתוך 14 המשפחות | error |
| B-02 | ‏hex כפול בין צבעים | warning |
| B-03 | קהל ↔ מערכת מידות, וטווח מידות הנעליים לפי קהל (§8) | error |
| B-04 | ערבוב מבוגרים וילדים, או K (‏girls+boys), רק במוצר ללא מידה | error |
| B-05 | ‏`clothing_eu` רק לנשים, ובעלים jeans, trousers, skirts ו-dresses | error |
| B-06 | חריגה מתחום ההתמחות של מותג מוכר: עלה או קהל מחוץ לרשימות שלו (§5). מותג לא מוכר הוא A-02 | warning |
| B-07 | ‏`modest` לפי §6.3 (error); מועמד ללא התגית (warning) | error / warning |
| B-08 | ‏`waterproof: true` ⇒ ‏`water_resistant` חסר או `true` | error |
| B-09 | ‏`max_laptop_inches` קיים ⇔ ‏`laptop_compartment: true` | error |
| B-10 | גובה עקב לפי עלה: heels ≥4; flats ≤1.5; sneakers ≤5 | warning |
| B-11 | אין מחיר, ₪, אחוזי הנחה, "מבצע", "במלאי", "אזל" או SKU ב-`nameHe` וב-`descriptionHe` | error |
| B-12 | שמות צבעים מהמילון ב-`nameHe` או ב-`descriptionHe` (מסמך החיפוש אינו כולל צבעים; צבע בתיאור עוקף את סינון הצבע) | warning |
| B-13 | לכל וריאנט צבע (מוצר ללא צבע אסור בקטלוג ההדגמה) | error |
| B-14 | ‏`metallic` בביגוד | warning |
| B-15 | ‏`intended_use: school` עם קהל מבוגרים | warning |
| B-16 | ‏`descriptionHe` באורך 150–600 תווים | warning |
| B-17 | ה-slug מתחיל בקוד המותג (עם מקפים) | error |
| B-18 | ‏D ב-SKU תואם לשורש ולקהל (§11.2) | error |
| B-19 | שם המותג (labelHe או code) מופיע ב-`nameHe` | warning |
| B-20 | בדיקת סבירות לסולמות (§6.2) | warning |
| B-21 | קטגוריית מוצר נוספת תחת שורש אחר משורש הראשית | warning |
| B-22 | יותר מ-2 קטגוריות מוצר נוספות, או יותר מ-4 קטגוריות נוספות בסך הכל | warning |
| B-23 | גיל כעובדה בשם או בתיאור ("לגיל 6", "גילאי 5–6") | warning |
| B-24 | המילים "כשר", "הלכה", "מהודר" בשם או בתיאור (`modest` אינו קביעה הלכתית, §6.3) | error |

**C — כיסוי והתפלגות**

| ID | כלל | `--batch` | `--final` |
|---|---|---|---|
| C-01 | ספירת מוצרים לכל (מחלקה, עלה) כמו ב-§4 | תקרה | שוויון (error) |
| C-02 | יוניסקס: 30 מוצרי U, ‏4 מוצרי K | תקרה | שוויון (error) |
| C-03 | ≥8 מוצרים לכל מותג; טווח היעד (§5) | — | error / warning |
| C-04 | 12%–15% SKUs פעילים במלאי 0 | — | warning |
| C-05 | 54–66 מוצרים במבצע | — | warning |
| C-06 | 9 מוצרים לא פעילים | תקרה | error |
| C-07 | 9 מוצרים פעילים שכל ה-SKUs שלהם אזלו | תקרה | error |
| C-08 | מינימום בקולקציות (§4.4) | — | error |
| C-09 | כל טענות הכיסוי ב-§17 מתקיימות | — | error |
| C-10 | סה"כ SKUs ‏1,800–2,100 | — | warning |
| C-11 | ≥25 מוצרים עם `modest` | — | warning |
| C-12 | ≥10 מוצרים עם 3 צבעים ומעלה | — | error |
| C-13 | 10–25 מוצרים עם קטגוריית מוצר נוספת | — | warning |
| C-14 | חריגות B-06 ≤15 מוצרים (5%) | — | warning |

### 15.3 דוח וקוד יציאה

```json
{
  "tool": "catalog-tool validate",
  "reportVersion": 1,
  "mode": "final",
  "startedAt": "2026-12-20T09:00:00Z",
  "durationMs": 1840,
  "inputs": [
    { "file": "catalog-registry.json", "sha256": "9a1f…" },
    { "file": "catalog-products-01.json", "sha256": "c27e…" }
  ],
  "result": "failed",
  "counts": { "errors": 2, "warnings": 1, "suppressedWarnings": 3, "products": 300, "variants": 1948, "images": 300 },
  "issues": [
    {
      "ruleId": "V-04", "severity": "error", "file": "catalog-products-01.json",
      "path": "$.products[12].variants[3].sku", "entity": "kalia-floral-midi-dress",
      "message": "SKU does not match the convention",
      "expected": "W-DRS-0001-LPK-40", "actual": "W-DRS-0001-PNK-40"
    },
    {
      "ruleId": "B-07", "severity": "error", "file": "catalog-products-01.json",
      "path": "$.products[40].attributes.style", "entity": "kalia-wrap-dress",
      "message": "modest requires sleeve_length in [elbow, three_quarter, long]", "expected": "elbow|three_quarter|long", "actual": "short"
    },
    {
      "ruleId": "V-09", "severity": "warning", "file": "catalog-products-01.json",
      "path": "$.products[51].variants", "entity": "sela-classic-wool-coat",
      "message": "regular price spread 31% exceeds 25%", "expected": "<=25%", "actual": "31%"
    }
  ],
  "stats": {
    "productsByLeaf": { "dresses": 16 },
    "outOfStockSkuRatio": 0.134,
    "productsOnSale": 61
  }
}
```

**קוד יציאה:**
- `0` — אין שגיאות (ייתכנו אזהרות).
- `1` — יש שגיאות.
- `2` — כשל קלט או שימוש: קובץ חסר, JSON שבור או פרמטר שגוי.

**הודעות:** באנגלית, כדי שה-LLM יוכל לתקן לפיהן. ‏`path` בתחביר JSONPath.

### 15.4 Dry-run: השער האחרון

**מה הוא עושה:**
- אחרי ולידציה נקייה, `import --dry-run` מריץ את **הייבוא האמיתי** דרך שירותי ה-Application מול מסד ההדגמה, בטרנזקציה שמבוטלת בסוף.
- הוא תופס כל כלל קוד שהוולידטור פספס (בשגיאה הראשונה), ומודד זמן ריצה.
- הנעילה הגלובלית מוחזקת לאורך הריצה, וקריאות אינן נחסמות (`CatalogConcurrencyTests`). ✅

**🔧 נדרש:** מצב rollback ב-`CatalogImportService`, וזמן ריצה בדוח.

---

## 16. אסטרטגיית ייבוא

### 16.1 מסד הדגמה נפרד

**מסד:** `shopping_demo`, באותו שרת PostgreSQL.
- ה-`shopping` הקיים וה-dev seed שבו נשארים fixture לבדיקות.
- **אין מחיקה ואין שינוי volumes.**

**למה מסד נפרד:** הייבוא הוא insert-only, ומדלג על קיימים (`CatalogImportService.cs:35-93`).
- השמות מתנגשים (`bags`, `material`, `closure_type`, `travel` …).
- ה-`allowedValues` הישנים היו גוברים, והייבוא היה נכשל או מצליח עם registry חסר.

**יצירה:** המסד נוצר בפקודה `CREATE DATABASE` חד-פעמית, דרך סקריפט מקומי.
- ה-volume כבר מאותחל, ולכן סקריפטי init של התמונה לא ירוצו.
- המיגרציות מוחלות דרך הכלי.
- ‏`Database:SeedDevelopmentCatalog=false` במסד הזה. ההגדרה קיימת (`Program.cs:63`). ✅

### 16.2 פקודות (כלי ייבוא חיצוני, 🔧)

| פקודה | פעולה |
|---|---|
| `validate --batch <file>` / `validate --final <dir>` | §15; דוח JSON וקוד יציאה |
| `import --dry-run <dir>` | ייבוא מלא בטרנזקציה שמבוטלת; דוח וזמן |
| `import <dir>` | registry בטרנזקציה אחת, ואז כל קובץ מוצרים בטרנזקציה משלו. רץ רק אחרי ולידציה נקייה על אותם קבצים (השוואת sha256) |
| `attach-images <file>` | ‏§14.5, דרך `AddImageAsync`; אידמפוטנטי |

**עקרונות:**
- **הכלי כותב רק דרך שירותי ה-Application**, באותה נעילה ובאותם כללים. אין SQL גולמי לנתוני הקטלוג.
- **מחרוזת החיבור** נקראת ממשתנה סביבה ולא מפרמטר, כדי שלא תופיע בהיסטוריה או בלוגים.
- **הכלי רץ במכולת ה-SDK** של Linux, דרך `scripts/dotnet.ps1` ו-`scripts/run-guarded.ps1`.

### 16.3 סדר

1. ‏`validate --final`: ‏0 שגיאות.
2. ‏`import --dry-run`: מצליח, וזמן הריצה נרשם ב-`docs/PROGRESS.md`.
3. ‏`import`.
4. בניית מסמכי חיפוש ו-embeddings: Phase 3.
5. אחרי שלב הצבע: ‏`validate` ל-attachments, ואז `attach-images`.

**שינויים אחרי הייבוא:**
- **אין מסלול עדכון בייבוא**, ובכוונה.
- שינוי בודד: דרך שירותי ה-Application.
- שינוי מקיף: מסד הדגמה חדש מהקבצים המעודכנים. מחיקת המסד הישן רק באישור מפורש.

---

## 17. מטריצת כיסוי (טענות שהוולידטור בודק, C-09)

**הגדרות:**
- **SKU זמין:** מוצר פעיל, וריאנט פעיל, `stockQuantity > 0`, וקטגוריה ראשית נראית.
- **מחיר אפקטיבי:** `salePrice ?? price`.

**הטענות נכתבות ב-`coverage-fixtures.json`** כתנאים על הנתונים, לא כרשימת slugs. כך ה-LLM יכול לייצר את המוצרים בחופשיות, והבדיקה נשארת דטרמיניסטית.
- **אין לקבוע מראש את שאלות ההערכה.**
- **את מוצרי הפיקסצ'רים מייצרים ראשונים**, במקטע נפרד (כ-45 מוצרים). הם נספרים בתוך החלוקה של §4.

| # | תרחיש | טענה (מינימום) |
|---|---|---|
| F01 | "נעלי ספורט לבנות במידה 38 עד 300" | ≥3 מוצרים תחת `sneakers`, קהל ∋ women, עם SKU זמין white/38 במחיר אפקטיבי ≤300. מתוכם ≥1 שעומד בתנאי **רק בזכות מבצע**, ו-≥1 ב-300.00 בדיוק |
| F02 | אותה שאלה, "לבנות" = לילדות | ≥3 מוצרים תחת `sneakers`, קהל = ‏`["girls"]`, עם SKU זמין במידה 38 ובמחיר אפקטיבי ≤300; ≥2 מהם בלי צבע white |
| F03 | "של אדידס" | אין מותג אמיתי (רשימה סגורה) → אין התאמה. החלופות מ-F01 |
| F04 | חיפוש לפי מותג | ≥5 מוצרי `stride_lab` עם SKU זמין white/38; ≥1 מוצר `stride_lab` שבו white/38 קיים במלאי 0 |
| F05 | אי-התאמה בין SKUs | ≥1 מוצר עם white/40 זמין, black/38 זמין ו-white/38 במלאי 0 |
| F06 | גבול מחיר | SKUs זמינים של נעלי נשים white/38 במחיר אפקטיבי 300.01, ‏300.00 ו-299.90 |
| F07 | מחיר אפקטיבי | מוצר עם מבצע על צבע אחד בלבד; מבצע שמוריד מתחת ל-300; מבצע על SKU במלאי 0 |
| F08 | משפחה מול צבע מדויק | ‏off_white ו-cream זמינים במידה 38 בנעלי נשים; ≥3 קודי צבע שונים ממשפחת blue בעלה אחד |
| F09 | צאצאי קטגוריה | מוצרים זמינים ב-casual, running ו-training |
| F10 | כמה קטגוריות | ≥45 מוצרים בקולקציה; ≥5 בשתיים; ≥10 עם קטגוריית מוצר נוספת. מוצר כזה מופיע **פעם אחת** בתוצאות של צומת אב משותף (למשל `bags`) |
| F11 | קטגוריה כבויה | ≥8 מוצרים ב-`last-season` |
| F12 | חסר מול שלילי | ב-outerwear, footwear ו-bags: ≥2 זוגות באותו עלה, `waterproof: false` מול מפתח חסר |
| F13 | אטום מול דוחה | ב-outerwear, footwear ו-bags, ≥3 מכל מצב: אטום בלבד; דוחה בלבד; שניהם false |
| F14 | תנאי שלילה | ≥5 נעליים עם `heel_height_cm: 0`; ≥5 נעלי נשים שאינן מעור; ≥3 מוצרים עם `hood: false` ב-sweatshirts או ב-outerwear |
| F15 | כמעט זהים | ≥6 זוגות באותו עלה, שהמאפיינים שלהם שונים **במפתח אחד בלבד** (חומר, אטימות, קהל, מותג), או שזהים במאפיינים ונבדלים רק במחיר או בזמינות מידה |
| F16 | מלאי | ≥5 SKUs במלאי 1; 9 מוצרים פעילים שכל ה-SKUs שלהם אזלו; ≥3 SKUs לא פעילים עם מלאי |
| F17 | מוצר לא פעיל | 9 מוצרים `isActive: false` |
| F18 | המלצה סמנטית | ≥12 תיאורים עם הקשר שימוש מפורש: אירוע בקיץ, טיול גשום, ראיון עבודה, יום ראשון בבית הספר, טיסה. **בדיקה ידנית** (warning) |
| F19 | השוואה | ≥3 קבוצות של ≥3 מוצרים באותו עלה עם מאפיינים מספריים: נפח, משקל, ריפוד |
| F20 | עברית דו-משמעית | SKUs זמינים בשתי המערכות `clothing_eu` 38 ו-`footwear_eu` 38; ‏`material: denim` מחוץ לעלה jeans (חצאית, ז'קט) |
| F21 | אין התאמה | אין מידה 47; אין `gold` בנעלי ריצה; אין מותג אמיתי |
| F22 | התאמות קרובות | בנעלי נשים: white/38 זמין ב-319.90; ‏white/38 במלאי 0; ‏off_white/38 זמין |
| F23 | שאלות המשך | ≥10 מוצרים עם ≥3 צבעים; ≥3 עלים עם פער של פי 2 ומעלה בין המחיר הזול ליקר |
| F24 | `modest` | ≥25 מוצרים עם התגית; ≥3 זוגות שמלות או חצאיות: אחת עם התגית, ואחת שאינה עומדת בתנאי אחד |
| F25 | Pagination | ‏`tops` עם ≥40 מוצרים זמינים (77 מתוכננים) |
| F26 | גיל ילדים | ‏≥3 מוצרי ביגוד לבנות ו-≥3 לבנים עם SKU זמין ב-116 או 122 ("לגיל 6") |

---

## 18. דירוגים (פורמט נפרד, עתידי)

הטבלאות `users` ו-`product_ratings` אינן ממומשות (`docs/DATABASE.md` §6). לכן **אין שדות דירוג בקטלוג**. 🔧

```json
{
  "formatVersion": 1,
  "users": [ { "key": "u001", "displayName": "מ. כהן" } ],
  "ratings": [
    { "productSlug": "stride-lab-court-leather-sneaker", "userKey": "u001", "rating": 5, "createdAt": "2026-10-03T09:12:00Z" }
  ]
}
```

**כללים:**
- `rating` שלם בין 1 ל-5.
- הצירוף (`productSlug`, `userKey`) ייחודי.
- `productSlug` קיים בקטלוג.
- **אין שדה ממוצע ואין שדה מונה.** הם יחושבו מהרשומות בלבד.
- **משתמשים:** כ-80 משתמשים סינתטיים, ולכן מוצר יכול לקבל לכל היותר 80 דירוגים.

**התפלגות מתוכננת:**
- ~35% מהמוצרים ללא דירוגים.
- ~35% עם 1–5 דירוגים.
- ~25% עם 10–40 דירוגים.
- ~5% עם 60–80 דירוגים.

**מקרה קצה:** דירוג יחיד של 5 מול 40 דירוגים בממוצע 4.6.

---

## 19. מערך ביצועים של 12,000 מוצרים (אחרי Phase 3)

- **יצירה:** סקריפט דטרמיניסטי (seeded RNG), באותו registry ובאותו פורמט, ללא תמונות.
- **מסד:** `shopping_perf`, נפרד משני האחרים.
- **ייבוא:** בחלקים של כ-500 מוצרים, כל חלק בטרנזקציה. 🔧 נדרש ניקוי change tracker בין חלקים (`ProductService.cs:39` טוען snapshot לכל מוצר).
- **embeddings:** וקטורים אקראיים מנורמלים עם שם מודל `perf-random`, לבדיקת latency בלבד. הם אינם מתערבבים עם מודל אמיתי (`CatalogQueries.cs:130`). ✅
- **מדדים:** latency ב-p50 וב-p95 של `FindAvailableProducts` ושל חיפוש nearest, ו-`EXPLAIN ANALYZE`.

---

## 20. רשימת השינויים הנדרשים

### 20.1 לפני הייבוא (חוסם)

| # | שינוי | קבצים עיקריים | בדיקות | מורכבות |
|---|---|---|---|---|
| 1 | מערכת `kids_eu` | `SizeSystems.cs:13-17`; שני CHECK ב-`CatalogConfigurations.cs:18,40-41,89`; מיגרציה; `docs/DATABASE.md` | יחידה: מערכת מוכרת; אינטגרציה: ה-CHECK מקבל `kids_eu` ודוחה ערך לא מוכר | נמוכה |
| 2 | יחידות קנוניות | ‏`AttributeDefinition.cs:54-57` (רשימה סגורה ושגיאה `unsupported_unit`); ‏`SearchDocumentBuilder.cs:24,63` (עברית, ‏`catalog-doc-v2`) | ‏`SearchDocumentTests.cs:108` → ‏`22.5 ליטר`; בדיקה חדשה ליחידה לא מוכרת | נמוכה |
| 3 | קריאת JSON קפדנית | `CatalogImportJson.cs:13-21` (‏`RespectRequiredConstructorParameters`, ‏`required`) | **קודם לבדוק** את ההתנהגות הנוכחית בשדה חסר, ואז לתקן | נמוכה |
| 4 | מסד `shopping_demo` | סקריפט יצירה; הגדרת חיבור | בדיקה ידנית; אין נגיעה ב-volume | נמוכה |
| 5 | כלי ייבוא (`validate`, `import`, `--dry-run`, `attach-images`) | פרויקט console חדש מעל Application ו-Infrastructure; מצב rollback ב-`CatalogImportService` | אינטגרציה: dry-run אינו משאיר שינויים; ריצה חוזרת אידמפוטנטית; attach אידמפוטנטי | בינונית |
| 6 | הוולידטור (§15) | בתוך הכלי; JSON Schema מוטמע (ספרייה בגרסה נעוצה, תוחלט במימוש) | בדיקת יחידה לכל כלל, עם קלט תקין ושגוי; בדיקה ש**כל** השגיאות נאספות | בינונית–גבוהה |
| 7 | יצירת `catalog-registry.json` מהמסמך | סקריפט דטרמיניסטי | ‏`validate` עליו נקי; R-08 | נמוכה |
| 8 | מדידת זמן ייבוא של 300 מוצרים | dry-run | תיעוד ב-`docs/PROGRESS.md` | נמוכה |
| 9 | צנרת תמונות (כלי חיצוני, לא קוד המוצר) | מניפסט, מצב, המרה, בקרה | שלב הניסיון. **ספק בתשלום רק באישור** | בינונית |

### 20.2 Phase 3

- כלי החיפוש:
  - מסנני מותג, קהל, מאפיינים ו-`onSale`.
  - pagination ומיון.
  - נרמול גיל ל-`kids_eu` (§8).
- מסמכי חיפוש ו-embeddings לקטלוג ההדגמה.
- הגשת תמונות (URL מ-storageKey).
- פונקציית בחירת התמונה לפי צבע, ו-`matchedColorCode` בתוצאות. לעולם לא תמונה של צבע אחר (§14.6).
- הצגת התאמת הגיל כהערכה בתשובות (§8), ו-`modest` כתגית קטלוג (§6.3).
- ניווט מחלקות ב-Angular, כמסננים קבועים על `target_audience`.

### 20.3 אופציונלי (💡)

- synonyms לכל ערך enum (מותגים, צבעים).
- min/max למאפיינים מספריים ב-registry.
- CHECK במסד על `color_family` ועל `unit`.
- בדיקת התנגשות `sortOrder` ב-Domain.
- ייבוא בחלקים (12k), וייבוא upsert.
- מבטי תמונה נוספים (`detail`, `interior`).
- טבלת מותגים עם תיאור.

---

## 21. סטטוס השאלות והמשך

**השאלות מגרסה 2 הוכרעו** (החלטות 14–19 ב-§1):

| # | שאלה | הכרעה |
|---|---|---|
| 1 | קוד מחלקה לביגוד יוניסקס למבוגרים | **U** נפרד |
| 2 | קריטריוני `modest` | הקריטריונים העובדתיים של §6.3, כתגית סגנון של הקטלוג ולא כקביעה הלכתית |
| 3 | תמונות בייבוא הראשוני | הראשית בלבד; תמונות הצבע אחר כך דרך `AddImageAsync`; לעולם לא תמונה של צבע אחר (§14.6) |
| 4 | קטגוריות נוספות | קולקציות **וגם** עלי מוצר, כשהשיוך הגיוני עסקית (§3.1); המאפיינים לפי הקטגוריה הראשית |
| 5 | כלל המותגים | מותג לא מוכר = שגיאה (A-02); חריגה מתחום ההתמחות = אזהרה (B-06) |
| 6 | `kids_eu` | מאושר; המיפוי בין גיל לגובה הוא הערכה (§8) |

**השלב הבא:** ביקורת נוספת על המסמך המלא. אחריה ייכתב הפרומפט למודל החיצוני. עד אז לא נוצרים נתונים ולא משתנה קוד.

**סיכונים עיקריים:**
1. **ערכים מומצאים ע"י ה-LLM** (מפתח, ערך enum, צבע).
   - *הפחתה:* registry סגור בפרומפט, וולידטור שאוסף את כל השגיאות.
2. **כפילויות בין מקטעים.**
   - *הפחתה:* טווחי NNNN מוקצים לכל מקטע, ו-U-06–U-09 בין קבצים.
3. **תמונה שאינה תואמת את הנתונים.**
   - *הפחתה:* ‏`visualSpec`, בקרת vision ובקרה אנושית.
4. **לוגו או טקסט בתמונות.**
   - *הפחתה:* ‏negative ובקרה.
5. **זמן:** יצירת הקטלוג מתחרה ב-Phase 3.
   - *הפחתה:* פיתוח מול ה-dev seed במקביל.
6. **שמות מותגים סינתטיים שמתנגשים בשמות קיימים.**
   - *הפחתה:* בדיקה ידנית לפני השימוש.
