# G3 — semantic and combined search on R2.2 (real Gemini query embeddings)

Space `{'model': 'gemini-embedding-2', 'dimensions': 768, 'profile': 'task-prefix-v1'}`; index coverage: 291/291 active products ready.

precision@5 is against a WEAK category label (see the eval file); 'structured order' = the same filters without a query vector (stable product order).

| kind | combined P@5 | structured-order P@5 |
|---|---|---|
| semantic | 0.92 | None |
| hybrid | 0.72 | 0.88 |
| text | 0.8 | 1.0 |

| latency (ms) | p50 | p95 |
|---|---|---|
| prepare | 31.1 | 71.6 |
| embed_query | 535.1 | 1175.6 |
| search | 97.4 | 182.2 |
| total | 668.1 | 1674.5 |
| structuredSearch | 81.3 | 127.8 |

## S1 (semantic) — משהו חם ונעים לימי חורף קרים

mode `semantic`, status `success` (structured: `incomplete_search`), warnings [], semantic text: 'משהו חם ונעים לימי חורף קרים'
eligible 282, indexed 282, index complete True; P@5 combined 1.0 vs structured None

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | צעיף אריג עם גדילים קצרים (0.312456) | scarves | ✓ |  |  |
| 2 | סוודר עם צמת סריגה מרכזית (0.316996) | knitwear | ✓ |  |  |
| 3 | צעיף אריג עם גדילים קצרים בשוליים מובלטים (0.317801) | scarves | ✓ |  |  |
| 4 | סריג אורז בצווארון גבוה עם חיבור אוכף (0.317966) | knitwear | ✓ |  |  |
| 5 | סוודר אורז בכתף נשמטת (0.319116) | knitwear | ✓ |  |  |

## S2 (semantic) — נעליים נוחות לעמידה ארוכה ביום עבודה

mode `semantic`, status `success` (structured: `incomplete_search`), warnings [], semantic text: 'נעליים נוחות לעמידה ארוכה ביום עבודה'
eligible 282, indexed 282, index complete True; P@5 combined 0.8 vs structured None

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | נעלי עקב רחב עם חרטום מרובע ושפה תחומה (0.321384) | heels |  |  |  |
| 2 | נעלי ריצה לשביל עם סוליה משוננת וחרטום מחופה (0.331997) | running-shoes | ✓ |  |  |
| 3 | נעלי ריצה עם שריכה א־סימטרית (0.333273) | running-shoes | ✓ |  |  |
| 4 | נעלי ריצה לשביל עם סוליה משוננת (0.333537) | running-shoes | ✓ |  |  |
| 5 | סניקרס מגרש עם לשון מחוברת (0.334678) | casual-sneakers | ✓ |  |  |

## S3 (semantic) — תיק שמתאים לנסיעת עבודה עם מחשב נייד

mode `semantic`, status `success` (structured: `incomplete_search`), warnings [], semantic text: 'תיק שמתאים לנסיעת עבודה עם מחשב נייד'
eligible 282, indexed 282, index complete True; P@5 combined 1.0 vs structured None

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | תיק מחשב עם לשונית למזוודה (0.185404) | laptop-bags | ✓ |  |  |
| 2 | תיק מחשב עם תחנת כתיבה נפתחת (0.212184) | laptop-bags | ✓ |  |  |
| 3 | תיק גב נפתח כמזוודה (0.212442) | backpacks | ✓ |  |  |
| 4 | תיק גב לנסיעות ברכבת – פוליאסטר (0.221455) | backpacks | ✓ |  |  |
| 5 | תיק גב לנסיעות ברכבת – ניילון (0.221765) | backpacks | ✓ |  |  |

## S4 (semantic) — בגד אלגנטי לאירוע ערב

mode `semantic`, status `success` (structured: `incomplete_search`), warnings [], semantic text: 'בגד אלגנטי לאירוע ערב'
eligible 282, indexed 282, index complete True; P@5 combined 1.0 vs structured None

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | שמלת סירה עם קפל קדמי (0.332256) | dresses | ✓ |  |  |
| 2 | שמלת פאנלים בגזרת טרפז באורך מידי (0.335046) | dresses | ✓ |  |  |
| 3 | שמלת סירה עם קפל קדמי וכיס צד (0.336681) | dresses | ✓ |  |  |
| 4 | שמלת אריג בחגורת קשירה עד הברך (0.341597) | dresses | ✓ |  |  |
| 5 | שמלת פאנלים בגזרת טרפז עד הברך (0.34668) | dresses | ✓ |  |  |

## S5 (semantic) — ציוד לטיול רגלי בטבע

mode `semantic`, status `success` (structured: `incomplete_search`), warnings [], semantic text: 'ציוד לטיול רגלי בטבע'
eligible 282, indexed 282, index complete True; P@5 combined 0.6 vs structured None

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | נעלי שטח עם חיזוק היקפי (0.305481) | hiking-boots | ✓ |  |  |
| 2 | תיק נסיעות עם הפרדה לנעליים (0.310293) | travel-bags |  |  |  |
| 3 | נעלי שטח עם צווארון מדורג (0.315826) | hiking-boots | ✓ |  |  |
| 4 | תיק נסיעות עם פתח לכל האורך (0.318224) | travel-bags |  |  |  |
| 5 | מכנסי טיולים קצרים עם כיס מפה (0.321261) | shorts | ✓ |  |  |

## S6 (semantic) — משהו קליל לקיץ חם

mode `semantic`, status `success` (structured: `incomplete_search`), warnings [], semantic text: 'משהו קליל לקיץ חם'
eligible 282, indexed 282, index complete True; P@5 combined 0.8 vs structured None

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | חולצה באריג קל עם צווארון פתוח (0.311493) | shirts-blouses | ✓ |  |  |
| 2 | חליפת בית במרקם ג׳רסי (0.316022) | sleepwear |  |  |  |
| 3 | חצאית מקסי בכיווץ עדין עם תפרי מכפלת (0.318426) | skirts | ✓ |  |  |
| 4 | חולצה באריג קל עם צווארון פתוח ולשונית צד (0.324011) | shirts-blouses | ✓ |  |  |
| 5 | חצאית מקסי בכיווץ עדין (0.328932) | skirts | ✓ |  |  |

## S7 (semantic) — בגדים להתאמן בחדר כושר

mode `semantic`, status `success` (structured: `incomplete_search`), warnings [], semantic text: 'בגדים להתאמן בחדר כושר'
eligible 282, indexed 282, index complete True; P@5 combined 1.0 vs structured None

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | חולצת אימון בפנלים צדדיים עם פס כתף (0.299117) | activewear | ✓ |  |  |
| 2 | חולצת אימון עם כיס מפתח (0.301141) | activewear | ✓ |  |  |
| 3 | חולצת אימון בפנלים צדדיים (0.308688) | activewear | ✓ |  |  |
| 4 | חולצת אימון עם פתח אוורור בגב וחיתוך גב (0.315106) | activewear | ✓ |  |  |
| 5 | חולצת חימום עם חפתים מתקפלים (0.31628) | activewear | ✓ |  |  |

## S8 (semantic) — בגדי בית נוחים לערב רגוע

mode `semantic`, status `success` (structured: `incomplete_search`), warnings [], semantic text: 'בגדי בית נוחים לערב רגוע'
eligible 282, indexed 282, index complete True; P@5 combined 1.0 vs structured None

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | חליפת בית במרקם ג׳רסי (0.245813) | sleepwear | ✓ |  |  |
| 2 | חליפת בית במרקם ג׳רסי עם פס כתף (0.287423) | sleepwear | ✓ |  |  |
| 3 | פיג׳מת אריג עם פס גימור (0.290222) | sleepwear | ✓ |  |  |
| 4 | פיג׳מת אריג עם פס גימור ולולאת עורף (0.323229) | sleepwear | ✓ |  |  |
| 5 | נעלי בית עם שפה מקופלת (0.337224) | slippers | ✓ |  |  |

## S9 (semantic) — משהו שיגן עליי מגשם

mode `semantic`, status `success` (structured: `incomplete_search`), warnings [], semantic text: 'משהו שיגן עליי מגשם'
eligible 282, indexed 282, index complete True; P@5 combined 1.0 vs structured None

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | מעיל גשם הנארז לכיס שרוול (0.25252) | raincoats | ✓ |  |  |
| 2 | מעיל גשם מתקפל עם כיס מעטפה (0.255406) | raincoats | ✓ |  |  |
| 3 | מעיל גשם ברכיסה דו־כיוונית (0.257364) | raincoats | ✓ |  |  |
| 4 | מעיל גשם עם שכמיית גב (0.260647) | raincoats | ✓ |  |  |
| 5 | מעיל גשם עם שכמיית גב וכיס שרוול (0.27624) | raincoats | ✓ |  |  |

## S10 (semantic) — אביזר קטן ושימושי למתנה

mode `semantic`, status `success` (structured: `incomplete_search`), warnings [], semantic text: 'אביזר קטן ושימושי למתנה'
eligible 282, indexed 282, index complete True; P@5 combined 1.0 vs structured None

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | ארנק מתקפל עם כיסי מניפה (0.346321) | wallets | ✓ |  |  |
| 2 | ארנק רוכסן שטוח עם מפריד מטבעות (0.353602) | wallets | ✓ |  |  |
| 3 | ארנק מתקפל עם מניפת כרטיסים נשלפת (0.35746) | wallets | ✓ |  |  |
| 4 | צעיף אריג עם גדילים קצרים (0.358739) | scarves | ✓ |  |  |
| 5 | צעיף ריב צר וארוך (0.360265) | scarves | ✓ |  |  |

## H1 (hybrid) — תיק נוח לנסיעות עבודה ארוכות

mode `hybrid_structured_semantic`, status `success` (structured: `success`), warnings [], semantic text: 'נוח לנסיעות עבודה ארוכות'
eligible 26, indexed 26, index complete True; P@5 combined 1.0 vs structured 1.0

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | תיק גב לנסיעות ברכבת – ניילון (0.290027) | backpacks | ✓ | תיק גב לנסיעות ברכבת – ניילון | backpacks |
| 2 | תיק גב לנסיעות ברכבת – פוליאסטר (0.295325) | backpacks | ✓ | תיק גב לנסיעות ברכבת – פוליאסטר | backpacks |
| 3 | תיק מחשב עם לשונית למזוודה (0.298108) | laptop-bags | ✓ | תיק גב נפתח כמזוודה | backpacks |
| 4 | תיק מחשב עם תחנת כתיבה נפתחת (0.304812) | laptop-bags | ✓ | תיק גב עם פתח מתגלגל ופס היקפי | backpacks |
| 5 | תיק סוף שבוע בחיתוך גלילי (0.30849) | travel-bags | ✓ | ילקוט עם כיס חזית מעוגל ולולאת צד | backpacks |

## H2 (hybrid) — נעליים עד 400 ש"ח שמתאימות להליכה ארוכה בעיר

mode `hybrid_structured_semantic`, status `success` (structured: `success`), warnings [], semantic text: 'מתאימות להליכה ארוכה בעיר'
eligible 42, indexed 42, index complete True; P@5 combined 0.8 vs structured 1.0

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | סניקרס עם לשונית אחיזה (0.275067) | casual-sneakers | ✓ | סניקרס מגרש עם תפר קשת – עור | casual-sneakers |
| 2 | סניקרס מגרש עם לשון מחוברת (0.28192) | casual-sneakers | ✓ | סניקרס מגרש עם תפר קשת – דמוי עור | casual-sneakers |
| 3 | נעלי בלרינה מתקפלות (0.284735) | flats |  | סניקרס עם לשונית אחיזה | casual-sneakers |
| 4 | נעלי ריצה עם גפה עוטפת (0.287647) | running-shoes | ✓ | סניקרס עם שתי רצועות סגירה | casual-sneakers |
| 5 | סניקרס סיפון בגזרה נמוכה עם חריץ בסוליה (0.288797) | casual-sneakers | ✓ | סניקרס מגרש עם לשון מחוברת | casual-sneakers |

## H3 (hybrid) — בגד לחורף

mode `hybrid_structured_semantic`, status `success` (structured: `success`), warnings [], semantic text: 'לחורף'
eligible 179, indexed 179, index complete True; P@5 combined 1.0 vs structured 1.0

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | מעיל קווילט עם ברדס (0.306262) | coats | ✓ | מעיל גשם עם שכמיית גב | raincoats |
| 2 | מעיל קווילט עם ברדס בתיפורי שוליים (0.309423) | coats | ✓ | מעיל גשם מתקפל עם כיס מעטפה | raincoats |
| 3 | מעיל עם צווארון עומד בתיפורי שוליים (0.312438) | coats | ✓ | מעיל קווילט עם ברדס | coats |
| 4 | מעיל קווילט עם ברדס וחפת מתכוונן (0.31279) | coats | ✓ | ז׳קט עבודה עם כיסי טלאי – כותנה | jackets |
| 5 | מעיל דשים ברכיסה כפולה עם לולאת תלייה (0.312908) | coats | ✓ | ז׳קט עבודה עם כיסי טלאי – פשתן | jackets |

## H4 (hybrid) — אביזר אופנה שמשלים מראה רשמי

mode `hybrid_structured_semantic`, status `success` (structured: `success`), warnings [], semantic text: 'משלים מראה רשמי'
eligible 18, indexed 18, index complete True; P@5 combined 0.4 vs structured 0.4

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | משקפי שמש במסגרת מרובעת (0.380425) | sunglasses |  | כובע שוליים בתיפורים מעגליים | hats |
| 2 | משקפי שמש במסגרת אובלית דקה (0.386112) | sunglasses |  | כובע מצחייה משישה חלקים | hats |
| 3 | משקפי שמש עגולים בגשר מפתח (0.390654) | sunglasses |  | כובע סרוג עם קיפול רחב | hats |
| 4 | חגורה עם אבזם אובלי בשוליים מובלטים (0.393922) | belts | ✓ | צעיף אריג עם גדילים קצרים | scarves |
| 5 | חגורת עור בתפר שוליים בגימור עדין (0.396982) | belts | ✓ | צעיף ריב צר וארוך | scarves |

## H5 (hybrid) — נעלי נשים שנוחות ליום עבודה ארוך

mode `hybrid_structured_semantic`, status `success` (structured: `success`), warnings [], semantic text: 'נוחות ליום עבודה ארוך'
eligible 32, indexed 32, index complete True; P@5 combined 0.4 vs structured 1.0

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | נעלי עקב רחב עם חרטום מרובע ושפה תחומה (0.323746) | heels |  | סניקרס מגרש עם תפר קשת – עור | casual-sneakers |
| 2 | סניקרס מגרש עם לשון מחוברת (0.340126) | casual-sneakers | ✓ | סניקרס מגרש עם תפר קשת – דמוי עור | casual-sneakers |
| 3 | נעלי בית עם עקב מתקפל (0.340376) | slippers |  | סניקרס עם לשונית אחיזה | casual-sneakers |
| 4 | נעלי ריצה לשביל עם סוליה משוננת וחרטום מחופה (0.341394) | running-shoes | ✓ | סניקרס עם שתי רצועות סגירה | casual-sneakers |
| 5 | נעלי עקב ברצועת גב (0.343037) | heels |  | סניקרס מגרש עם לשון מחוברת | casual-sneakers |

## T1 (text) — תיק שמתאים לטיסות

mode `hybrid_structured_semantic`, status `insufficient_evidence` (structured: `insufficient_evidence`), warnings ['text_requirements_not_assessed'], semantic text: 'מתאים לטיסות'
eligible 26, indexed 26, index complete True; P@5 combined 0.8 vs structured 1.0

| # | combined (distance) | category | | structured order | category |
|---|---|---|---|---|---|
| 1 | תיק מחשב עם לשונית למזוודה (0.320472) | laptop-bags |  | תיק גב לנסיעות ברכבת – ניילון | backpacks |
| 2 | תיק נסיעות עם פתח לכל האורך (0.320773) | travel-bags | ✓ | תיק גב לנסיעות ברכבת – פוליאסטר | backpacks |
| 3 | תיק גב נפתח כמזוודה (0.335953) | backpacks | ✓ | תיק גב נפתח כמזוודה | backpacks |
| 4 | תיק סוף שבוע בחיתוך גלילי (0.335983) | travel-bags | ✓ | תיק גב עם פתח מתגלגל ופס היקפי | backpacks |
| 5 | תיק נסיעות עם הפרדה לנעליים (0.336521) | travel-bags | ✓ | ילקוט עם כיס חזית מעוגל ולולאת צד | backpacks |
