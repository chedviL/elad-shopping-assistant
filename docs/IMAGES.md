# תמונות הקטלוג: אימות, העברה ל-Cloud Storage ושיוך ל-DB

מסמך תפעולי. החוזה עצמו: [CATALOG_GENERATION_REVIEW.md](CATALOG_GENERATION_REVIEW.md) ‏§11.3 (storageKey), ‏§14 (תמונות), כללי I-01–I-11.
פקודת השיוך: [CATALOG_IMPORT.md](CATALOG_IMPORT.md) (`attach-images`).

## המצב

| פריט | ערך |
|---|---|
| קטלוג | R2.2: ‏300 מוצרים, ‏2,068 SKU |
| תמונות צפויות | 750: ‏300 ראשיות (אחת לכל מוצר, צבע הווריאנט הראשון) + 450 תמונות צבע (אחת לכל צבע נוסף) |
| מקור הקבצים | Google Drive, ‏`catalog-images/prod/final/<storageKey>` (פלט `produce.py finalize`) |
| דוחות היצירה | Drive, ‏`catalog-images/prod/reports/` (‏`images_manifest.json`, ‏`image-attachments.json`, ‏`qa_report.json`) ו-`prod/state.json` |
| יעד | ‏`gs://shopping-product-images-517221` (פרויקט `shopping-assistant-517221`, ‏`ME-WEST1`) |

ה-300 הראשיות כבר נמצאות ב-DB מהייבוא (רשומות `product_images`). ‏`attach-images` מוסיף רק את 450 תמונות הצבע.

## ה-bucket והרשאות

- פרטי: ‏Public Access Prevention ‏`enforced`, ‏Uniform bucket-level access.
- ‏`shopping-api@…` מקבל `roles/storage.objectViewer` בלבד (קריאה).
- אין Service Account Keys. ההעלאה רצה ב-Colab בזהות של בעלת הפרויקט (`auth.authenticate_user`).
- מבנה:
  - ‏`catalog/products/<slug>/<NN>-<view>-<color>.webp`: התמונות בלבד. זה מה שה-DB מפנה אליו.
  - ‏`ops/image-transfer/inputs/`: קובצי הקלט של המחברת (קטלוג, registry, manifest, ‏`check_images.py`), נבדקים לפי SHA-256.
  - ‏`ops/image-transfer/runs/<זמן>/`: דוחות כל הרצה (בדיקה, QC, ‏dry run, ‏ledger, אימות, דפי סקירה). לא נדרסים.

## הכלים

| קובץ | תפקיד |
|---|---|
| [`scripts/images/check_images.py`](../scripts/images/check_images.py) | אימות מלא, Python stdlib (ו-Pillow אם קיים). בונה את קבוצת התמונות הצפויה **מהקטלוג** ומשווה בשני הכיוונים למניפסט, ל-attachments ולקבצים |
| [`scripts/images/test_check_images.py`](../scripts/images/test_check_images.py) | 20 בדיקות. כל אחת משבשת פרט אחד ומוודאת שהכלל המתאים נכשל |
| [`scripts/images/drive_to_gcs.ipynb`](../scripts/images/drive_to_gcs.ipynb) | מחברת Colab: ‏Drive ← בדיקה ← QC ← dry run ← העלאה ← אימות |
| [`scripts/images/build_notebook.py`](../scripts/images/build_notebook.py) | בונה את המחברת עם ה-hashes המוצמדים של הקלט |

### מה `check_images.py` בודק

- **מזהים ושיוכים:**
  - המוצר קיים בקטלוג, והצבע קיים ב-registry ובווריאנטים של אותו מוצר.
  - ‏`displayOrder` לפי סדר ההופעה הראשונה של הצבע, ו-`isPrimary`/`stage` בהתאם.
  - ‏storageKey שווה בדיוק לתבנית, ו-view אחיד בכל המוצר.
  - ‏colorHex שווה ל-registry, ו-referenceStorageKey מצביע לראשית.
  - ‏altText בעברית, ‏1–200 תווים, ומזכיר את שם הצבע.
  - הראשית במניפסט זהה לרשומה בקטלוג (I-06), וצבעה הוא צבע הווריאנט הראשון (V-13).
- **שלמות:**
  - אין כפילויות storageKey או (מוצר, צבע).
  - אין רשומה חסרה ואין רשומה עודפת מול הקטלוג.
  - ה-attachments זהים אחד-לאחד לשלב color במניפסט.
- **קבצים:**
  - כל רשומה עם קובץ, ואין קבצים יתומים.
  - כותרת RIFF/WebP תקינה, וגודל ה-RIFF שווה לגודל הקובץ (מזהה קטיעה).
  - ‏1200×1500, ‏8KB–300KB.
  - פענוח מלא, ותמונה שאינה כמעט אחידה (ריקה).
  - ‏SHA-256 לכל קובץ, ואין שני קבצים זהים בבתים.

```powershell
python -I scripts/images/test_check_images.py
python -I scripts/images/check_images.py --catalog catalog-data/releases/r2.2/catalog-products-r2.2.json `
    --registry catalog-data/registry/contract-2.1/catalog-registry.json --manifest <images_manifest.json> `
    [--attachments <image-attachments.json>] [--files-dir <dir>] --report <report.json> [--ledger <ledger.json>]
```

### המחברת (Colab)

1. **הכנה:** התחברות, וקובצי הקלט מה-bucket עם בדיקת SHA-256.
2. **העתקה:** מ-Drive לדיסק הזמני של Colab. לא למחשב המקומי.
3. **אימות:** ‏`check_images` על הקבצים. בנוסף, המניפסט ב-Drive חייב להיות זהה למניפסט המאושר. כל שגיאה עוצרת את התאים הבאים.
4. **QC:**
   - סיכום מצב האישור של כל תמונה מ-`state.json`: אושרה אוטומטית, אושרה בסקירה, או "accepted as is".
   - בדיקות זולות ללא AI:
     - צבע המוצר מול ה-hex ‏(ΔE).
     - דמיון מבנה בין תמונת צבע לראשית.
     - צבע זהה לראשית (צביעה שלא בוצעה).
     - כמעט-כפילות בין מוצרים.
   - דפי סקירה לכל 750 התמונות: שורה לכל מוצר, וחשודות מסומנות באדום.
5. **Dry run:**
   - חסר ← `upload`.
   - קיים עם MD5 וגודל זהים ← `skip_identical`.
   - קיים בתוכן אחר ← `conflict`, עוצר.
   - אובייקט לא צפוי תחת `catalog/` ← עוצר, לא נמחק.
6. **העלאה:**
   - יצירה בלבד (`if_generation_match=0`), כך שאובייקט קיים לא נדרס לעולם.
   - ‏`image/webp`, ו-sha256 במטא-דאטה.
   - עד 3 ניסיונות, ואימות MD5 אחרי כל קובץ.
   - ה-ledger נשמר כל 25 קבצים.
7. **אימות סופי:** בדיוק 750 אובייקטים תחת `catalog/products/`, עם אותם נתיבים, MD5, גודל, content-type ו-sha256. הדוחות מועתקים ל-`ops/`.

**אידמפוטנטיות:** הרצה חוזרת מדלגת על כל מה שכבר עלה. ההרצה נבדקה בסימולציה מלאה (Drive ו-GCS מדומים, 750 קבצים):
- ריצה ראשונה: 750 הועלו ואומתו.
- ריצה חוזרת: 0 העלאות.
- אובייקט ששונה: דווח כ-conflict, ההעלאה סורבה והאובייקט לא נגע.

**Upload Ledger** (`upload-ledger.json`): לכל תמונה נשמרים:
- storageKey, ‏productSlug, ‏colorCode, ‏isPrimary, ‏displayOrder, ‏altText.
- נתיב המקור ב-Drive, ‏sha256, ‏md5, גודל ומימדים.
- סטטוס בדיקה וסטטוס העלאה.

השדות התפעוליים נשמרים רק ב-ledger, ולא בחוזה הייבוא.

## הצגת התמונות באתר: המלצה

ה-bucket נשאר פרטי. .NET בונה לכל storageKey ‏**Signed URL** (V4, קריאה בלבד, תוקף קצר, למשל 15–60 דקות) בזהות `shopping-api`, ומחזיר אותו בתוצאות.
- התמונות לא עוברות דרך השרת, ואין צורך לשנות את Public Access Prevention.
- ב-Cloud Run החתימה נעשית דרך IAM Credentials ‏(`signBlob`). לשם כך `shopping-api` צריך `roles/iam.serviceAccountTokenCreator` **על עצמו בלבד**. זו הרשאה שעוד לא הוענקה, וטעונה אישור.
- חלופה פשוטה יותר אם יוחלט כך: הגשה דרך endpoint ב-.NET (‏`/api/images/{key}`) עם cache headers.
- החלופה הפשוטה ביותר, bucket ציבורי לקריאה, דורשת לבטל Public Access Prevention. **לא** בוצעה.

בכל מקרה ה-URL נבנה בשרת, בפונקציית הבחירה הקיימת (`ProductImageSelection.ForColor`). המודל לא ממציא URL.

## שיוך ל-DB (פקודה לשחזור)

הקובץ `image-attachments.json` (450 רשומות, ‏sha256 `300fd2effb10d2e269cc122eac6795eab964c75afaa8c32f36bcc7532aaa651d`):
- מקורו ב-`produce.py finalize`.
- עותק שלו נשמר ב-`gs://shopping-product-images-517221/ops/image-transfer/runs/20261210T045837Z/`.
- במחשב המקומי הוא נמצא ב-`catalog-data/images/r2.2/` (מחוץ ל-Git).

```powershell
# 0. אימות הקובץ מול הקטלוג והמניפסט
python -I scripts/images/check_images.py --catalog catalog-data/releases/r2.2/catalog-products-r2.2.json `
    --registry catalog-data/registry/contract-2.1/catalog-registry.json `
    --manifest catalog-data/images/r2.2/images_manifest.json --attachments catalog-data/images/r2.2/image-attachments.json
# 1. dry run (טרנזקציה שתמיד מתבטלת), ואז ריצה אמיתית, ואז ריצה חוזרת לבדיקת אידמפוטנטיות
./scripts/run-guarded.ps1 -TimeoutSeconds 300 -LogName attach -DockerCleanupLabel 'elad-shopping.dev=1' -FilePath powershell `
    -Arguments '-NoProfile -File ./scripts/catalog-tool.ps1 -Database <db> attach-images --file /data/images/r2.2/image-attachments.json --dry-run --report /reports/attach-images-r2.2-dry-run.json'
#    אותה פקודה בלי --dry-run (ועם --report אחר)
```

**בענן:**
- אותה פקודה ואותו קובץ, מול ה-DB של הסביבה (`CATALOG_DB_CONNECTION` ו-`--target-database`).
- התנאי המוקדם: ה-DB מכיל את R2.2 עם 300 הראשיות, וכל 750 האובייקטים כבר ב-bucket.
- **לא** מייבאים מחדש את הקטלוג.

## תוצאות (2026-12-10)

**העלאה ל-Cloud Storage** (הרצת המחברת `20261210T045837Z`):

| בדיקה | תוצאה |
|---|---|
| קבצים ב-Drive ‏`prod/final` | 750, כולם עם רשומה במניפסט, ואין יתומים |
| אימות `check_images` | ‏750/750 עברו, 0 שגיאות, 0 אזהרות. המניפסט ב-Drive זהה למאושר |
| הקבצים | כולם WebP ‏1200×1500, ‏14–285KB, ואין שני קבצים זהים (SHA-256) |
| הועלו | 750 (‏`uploaded`), 0 התנגשויות |
| אימות ב-bucket | בדיוק 750 אובייקטים תחת `catalog/products/`, ‏MD5, גודל ו-sha256 זהים ל-ledger, ‏`image/webp`. נבדק גם בנפרד, מקומית, מרשימת ה-bucket |

**שיוך ל-DB.** הבדיקה נעשתה בעותק נפרד, `shopping_images`:
- הוא נוצר מ-`shopping_demo` ב-`pg_dump`/`pg_restore`. אין נעילה של המקור, ושום דבר לא נמחק.
- טביעות האצבע (MD5 לכל טבלה) של העותק היו זהות למקור לפני השיוך.

| בדיקה | תוצאה |
|---|---|
| ‏`attach-images --dry-run` | ‏`added=450`, ‏0 issues. ה-DB לא השתנה |
| ‏`attach-images` | ‏`added=450 skippedIdentical=0` |
| ריצה חוזרת | ‏`added=0 skippedIdentical=450` |
| מוצרים / SKU | ‏300 / ‏2,068 |
| תמונות | ‏750: ‏300 ראשיות (בדיוק אחת לכל מוצר) ו-450 תמונות צבע |
| ‏storage_key כפול, (מוצר, צבע) כפול, ‏display_order כפול | 0 / 0 / 0 |
| תמונה בלי צבע, או עם צבע שאינו בווריאנטים של המוצר | 0 / 0 |
| צבע של מוצר בלי תמונה | 0. לכל צבע יש תמונה משלו, ולכן אין צורך ב-placeholder בקטלוג הזה |
| ‏storage_key שלא לפי התבנית | 0 |
| מפתחות ב-DB שחסרים ב-bucket, ואובייקטים ב-bucket שאינם ב-DB | 0 / 0 |
| שאר הטבלאות (מוצרים, וריאנטים, קטגוריות, מאפיינים, צבעים, מידות, מסמכי חיפוש, מיגרציות) | טביעות האצבע זהות לפני ואחרי. רק `product_images` השתנתה |
| ‏`shopping_demo` | טביעות האצבע זהות לפני ואחרי. לא שונה |

**הצגה לפי צבע.** ‏`ProductImageSelection.ForColor` (Domain) מחזיר רק תמונות של הצבע שנבחר, ולעולם לא תמונה של צבע אחר.
- בדיקות היחידה הקיימות מכסות את הכלל. הן לא הורצו מחדש בשלב הזה, כי הקוד לא השתנה.
- בקטלוג הזה לכל (מוצר, צבע) יש בדיוק תמונה אחת.

## היקף האישור החזותי

בעלת הפרויקט אישרה את 750 התמונות **לצורך השלב הנוכחי**. האישור **אינו** הוכחה להתאמה חזותית מלאה.
- **בקרת היצירה (`produce.py`):**
  - 654 אושרו אוטומטית (בקרת vision).
  - 9 אושרו בסקירה ידנית.
  - **87 אושרו "as is"**, למרות הערות הבקרה. רובן "color does not match", וחלקן "wrong product type" או פרט עיצובי חסר.
- **בדיקות המחברת:** סימנו 111 תמונות חשודות בסך הכול. ביניהן 13 עם סטיית צבע (ΔE), ‏11 שצבען דומה לראשית, ו-4 עם צורה שונה מהראשית.
- **בדיקה חזותית בשלב הזה:** לא נעשתה בדיקה חזותית נוספת, לא מלאה ולא מדגמית.
- **לסקירה עתידית:** הרשימה ודפי הסקירה נמצאים ב-`ops/image-transfer/runs/20261210T045837Z/` (‏`qc-summary.json`, ‏`sheets/suspects-*.jpg`, ‏`sheets/all-*.jpg`).
- **החלפת תמונה בעתיד:** storageKey חדש או אובייקט חדש. המחברת לעולם לא דורסת, ו-`attach-images` לעולם לא מעדכן רשומה קיימת.
