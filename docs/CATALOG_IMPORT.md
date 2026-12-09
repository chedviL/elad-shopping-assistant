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

הרשימה המלאה של כללי הסכמה: [DATABASE.md](DATABASE.md).
