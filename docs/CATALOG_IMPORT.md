# פורמט ייבוא קטלוג / Seed — גרסה 1

קובץ JSON (camelCase) שנטען דרך `CatalogImportService`.
- הוא עובר **דרך אותם use cases ואותו אימות** כמו כל כתיבה אחרת. אין מסלול עוקף.
- ה-seed של הפיתוח הוא קובץ כזה: [`backend/Shopping.Infrastructure/Seed/dev-catalog.json`](../backend/Shopping.Infrastructure/Seed/dev-catalog.json), ‏embedded resource.
- הוא נטען בעלייה רק כאשר `Database:SeedDevelopmentCatalog=true`, וזה מותר ב-Development בלבד.

## התנהגות

| תכונה | משמעות |
|---|---|
| **אטומי** | כל הקובץ הוא טרנזקציה אחת. ישות לא תקינה אחת מבטלת את כל הקובץ |
| **Insert-only** | ישות שהמפתח הטבעי שלה כבר קיים מדולגת ומדווחת (`Skipped`). היא לעולם לא מעודכנת או נמחקת |
| **אידמפוטנטי** | הרצה חוזרת של אותו קובץ לא משנה דבר. נתונים שנערכו ב-DB אחרי ייבוא קודם לא מתאפסים |
| **גרנולריות מוצר** | slug קיים מדלג על המוצר כולו, כולל הווריאנטים והתמונות שלו |
| **קריאה קפדנית** | שדה לא מוכר (שגיאת כתיב), `null` בשדה חובה, או מספר כמחרוזת (`"249.90"`) — נדחים (`invalid_import_file`) |
| **כל השדות חובה** (מ-Phase 3A, חוזה v2.1) | כל שדה במבנה חייב להופיע במפורש, גם כשערכו `null` (למשל `"salePrice": null`). שדה חסר נדחה (`invalid_import_file`); אין ברירות מחדל שקטות |

הדוח (`CatalogImportReport`) מחזיר את מספר הישויות שנוצרו מכל סוג, ואת רשימת הדילוגים בפורמט `kind:key`
(למשל `product:leather-handbag`).

## מבנה

```jsonc
{
  "formatVersion": 1,                       // חובה; גרסה אחרת נדחית (unsupported_format_version)
  "colors": [
    { "code": "black", "nameHe": "שחור", "colorFamily": "black", "hexCode": "#000000" }
  ],
  "sizes": [
    { "sizeSystem": "footwear_eu", "label": "38", "sortOrder": 38 }
  ],
  "attributeDefinitions": [
    {
      "key": "material", "labelHe": "חומר", "description": "Main material of the product.",
      "dataType": "enum",                   // boolean | integer | decimal | text | enum | enum_list
      "allowedValues": [ { "value": "leather", "labelHe": "עור" } ],   // לטיפוסי enum בלבד
      "unit": null,                         // לטיפוסים מספריים בלבד (למשל "l")
      "synonyms": ["בד"], "isFilterable": true, "isSearchable": true
    }
  ],
  "categories": [                           // הורה חייב להופיע קודם בקובץ, או להיות קיים כבר ב-DB
    {
      "slug": "running-shoes", "parentSlug": "footwear", "nameHe": "נעלי ריצה",
      "descriptionHe": null, "displayOrder": 10, "isActive": true,
      "allowedSizeSystems": null,           // null = ירושה; [] = ללא מידות; ["footwear_eu"]
      "attributes": [ { "key": "material", "isRequired": true, "displayOrder": 5 } ]
    }
  ],
  "products": [
    {
      "slug": "city-running-shoe", "primaryCategorySlug": "running-shoes",
      "additionalCategorySlugs": [],
      "nameHe": "נעלי ריצה עירוניות", "descriptionHe": "…",
      "attributes": { "material": "mesh", "waterproof": false, "intended_use": ["running"] },
      "isActive": true,                     // true = פרסום: דורש וריאנט פעיל וכל מאפייני החובה
      "variants": [
        { "sku": "SHOE-CR-BLK-38", "colorCode": "black", "sizeSystem": "footwear_eu", "sizeLabel": "38",
          "price": 349.00, "salePrice": null, "stockQuantity": 0, "isActive": true }
      ],
      "images": [
        { "storageKey": "catalog/products/city-running-shoe/main.webp", "colorCode": null,
          "altText": "נעלי ריצה שחורות", "displayOrder": 0, "isPrimary": true }
      ]
    }
  ]
}
```

סדר העיבוד: צבעים → מידות → מאפיינים → קטגוריות (ושיוכי מאפיינים) → מוצרים.

## כללים עיקריים לכותבי קבצים

- **מפתחות טבעיים:**
  - slug: `^[a-z0-9]+(-[a-z0-9]+)*$`
  - code/key: `^[a-z][a-z0-9_]*$`
  - SKU: `^[A-Z0-9]+(-[A-Z0-9]+)*$`
  - hex: `#RRGGBB` באותיות גדולות
- **מאפייני מוצר:**
  - מפתח שלא ידוע ערכו — **משמיטים**. ‏`null` נדחה, ו-`false` פירושו "ידוע שלא".
  - הטיפוס חייב להתאים להגדרה: ‏`integer` בלי שבר, ו-`enum_list` הוא מערך של קודים מותרים.
- **וריאנטים:**
  - לכל הווריאנטים של מוצר יש צבע, או שלאף אחד אין. אותו דבר לגבי מידה.
  - כל המידות של מוצר הן מאותה מערכת, וגם היא חייבת להיות מותרת בקטגוריה הראשית.
  - השילוב (צבע, מידה) ייחודי במוצר.
- **מחירים:** ‏`price > 0` עם עד 2 ספרות עשרוניות, ‏`0 < salePrice ≤ price`, ‏`stockQuantity ≥ 0`.
- **תמונות:**
  - `storageKey` הוא נתיב יחסי וייחודי בכל הקטלוג, לא URL.
  - `colorCode` חייב להיות צבע של אחד הווריאנטים.
  - לכל היותר תמונה אחת `isPrimary`.

- **מערכות מידות:** ‏`clothing_alpha`, `clothing_eu`, `footwear_eu`, `kids_eu` (מידות ילדים לפי גובה, 92–164).
- **יחידות:** רשימה סגורה בלבד: ‏`cm`, `l`, `g`, `in`. במסמך החיפוש הן מוצגות בעברית (ס״מ, ליטר, גרם, אינץ'). יחידה אחרת נדחית (`unsupported_unit`).

הרשימה המלאה של כללי הסכמה: [DATABASE.md](DATABASE.md).

---

## כלי הקטלוג (`catalog-tool`, מ-Phase 3A)

אפליקציית קונסול ב-[`backend/Shopping.CatalogTool`](../backend/Shopping.CatalogTool). היא כותבת **רק** דרך `CatalogImportService` ושירותי ה-Application,
באותה טרנזקציה ובאותה נעילת advisory כמו כל כתיבה אחרת.

| פקודה | מה עושה | נוגעת ב-DB |
|---|---|---|
| `validate` | בודקת release (או קובצי מוצרים) מול ה-registry וכללי החוזה: ‏S/U/R/A/V/I/B/C וכיסוי F01–F26 | לא |
| `import --dry-run` | אימות מלא, ואז ייבוא אמיתי בתוך טרנזקציה שתמיד מתבטלת (rollback), עם זמני כל שלב | קריאה + כתיבה שמתבטלת |
| `import` | אימות, בדיקות DB (‏U-11, U-12), ואז ייבוא insert-only אידמפוטנטי | כן |
| `update-descriptions [--dry-run]` | עבור release שמשנה רק `descriptionHe` (למשל R2.2): אימות מלא של ה-release, בדיקת changelog, בדיקות DB, ואז החלפת התיאורים בטרנזקציה אחת ובדיקה לקריאה בלבד אחרי ה-commit | כן |
| `attach-images` | מצרפת תמונות למוצרים קיימים מקובץ `image-attachments.json`: הכול או כלום, ותמונה זהה שכבר קיימת מדולגת | כן |
| `migrate` | מחילה מיגרציות EF על ה-DB שנבחר | כן |

**כללי בטיחות:**
- מחרוזת החיבור נקראת **רק** מ-`CATALOG_DB_CONNECTION`. ‏`--target-database` חובה בכל פקודה שנוגעת ב-DB, והכלי מסרב לרוץ אם שם ה-DB במחרוזת שונה ממנו.
- קודי יציאה: ‏`0` הצלחה, ‏`1` שגיאות אימות או ייבוא, ‏`2` שגיאת קלט או שימוש.
- `--allow-pending-images` מאשר מוצרים ללא תמונות (אזהרה I-07). אושר **לסביבת ההדגמה המקומית בלבד**.
- אזהרות ניתנות להשתקה רק דרך קובץ `--suppressions` עם סיבה לכל פריט. השתקה שלא נוצלה מדווחת (`SUP-01`). שגיאות אינן ניתנות להשתקה.

**סדר העבודה (חוזה §16.3):**

```powershell
./scripts/dotnet.ps1 build Shopping.slnx                       # (backend/) הכלי רץ מה-DLL הבנוי
./scripts/demo-db.ps1                                          # יוצר shopping_demo רק אם אינו קיים
./scripts/catalog-tool.ps1 -Database shopping_demo migrate
./scripts/catalog-tool.ps1 validate --registry /data/registry/contract-2.1 --release /data/releases/r2.1 `
    --suppressions /data/validation/suppressions-r2.1.json --allow-pending-images --report /reports/validate-r2.1.json
./scripts/catalog-tool.ps1 -Database shopping_demo import --registry /data/registry/contract-2.1 --release /data/releases/r2.1 `
    --suppressions /data/validation/suppressions-r2.1.json --allow-pending-images --dry-run --report /reports/dry-run-r2.1.json
# ואחרי dry run נקי: אותה פקודה בלי --dry-run
```

- כל הרצה עוברת דרך `scripts/run-guarded.ps1`, אחת בכל פעם.
- `scripts/catalog-tool.ps1` מריץ את הכלי בקונטיינר ה-SDK. ‏`catalog-data/` מחובר לקריאה בלבד ב-`/data`, והדוחות נכתבים ל-`.logs/catalog-tool/` (‏`/reports`).
- עם `-Database`, הקונטיינר מצטרף לרשת ה-compose ומקבל את מחרוזת החיבור לפי שם משתנה. הערך לא מופיע בשורת פקודה או בלוג.

**שלמות ה-release וה-registry:**
- ה-release נבדק מול ה-MANIFEST שלו: ‏SHA-256 לכל קובץ, וגם hash של מסמך החוזה (‏R-08). ה-hash מתקבל בשלוש צורות: ‏LF, ‏CRLF או הבתים כפי שהם, כי שורות הקובץ תלויות בפלטפורמה.
- ה-registry (צבעים, מידות, מאפיינים, קטגוריות, כללים וסכמת JSON) נוצר באופן דטרמיניסטי מהחוזה על ידי
  [`scripts/catalog/generate_registry.py`](../scripts/catalog/generate_registry.py) (Python stdlib בלבד), עם MANIFEST משלו.
  הרצה חוזרת נותנת בתים זהים.
- `catalog-data/` (ה-releases, ה-registry וקובצי ההשתקה) **אינו** ב-Git. חוזה הנתונים (`docs/CATALOG_GENERATION_REVIEW.md`) כן במאגר,
  כדי שאפשר יהיה לשחזר את ה-registry ולהריץ את בדיקות המחולל בכל מחשב. בלי החוזה הבדיקות נכשלות, ולא מדלגות.

**release שמשנה רק תיאורים (מ-R2.2):**
- הייבוא הוא insert-only, ולכן מוצרים שכבר יובאו לא מתעדכנים בייבוא חוזר.
- [`scripts/catalog/apply_description_patch.py`](../scripts/catalog/apply_description_patch.py) בונה release חדש מ-release קיים ומקובץ תיאורים
  (`{"formatVersion": 1, "descriptions": [{"slug", "descriptionHe"}]}`):
  - הסקריפט דטרמיניסטי ומחליף רק את מחרוזות `descriptionHe`.
  - הוא כותב changelog, ‏ledger ו-MANIFEST, ולעולם לא דורס release קיים.
  - הוא נעצר על קובץ שלא מכסה בדיוק את מוצרי ה-release, על טקסט לא מנורמל, ועל כל הבדל אחר.
- `catalog-tool update-descriptions` מעדכן DB שכבר מכיל את ה-release הקודם:
  - הוא דורש changelog שכל השינויים בו הם `replace /descriptionHe` ותואמים ל-release, וגם U-11 (כל המוצרים קיימים) ו-U-12.
  - העדכון עובר דרך `ProductService.UpdateDescriptionsAsync`: טרנזקציה אחת ונעילת הקטלוג. הערך הישן הוא תנאי מוקדם, ולכן עריכה ידנית מאוחרת לא נדרסת בשקט.
  - מסמכי החיפוש נבנים מחדש באותו commit (‏hash חדש, ‏`pending`). הרצה חוזרת לא משנה דבר.

```powershell
python -I scripts/catalog/apply_description_patch.py --base catalog-data/releases/r2.1 `
    --patch catalog-data/patches/catalog-descriptions-refined.json --notes <notes.md> --out catalog-data/releases/r2.2 --release R2.2
./scripts/catalog-tool.ps1 -Database shopping_demo update-descriptions --registry /data/registry/contract-2.1 --release /data/releases/r2.2 `
    --suppressions /data/validation/suppressions-r2.2.json --allow-pending-images --dry-run
```
