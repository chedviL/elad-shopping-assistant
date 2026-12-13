# סטטוס הממצאים: ביקורת והערכה מול הגרסה המועמדת

המסמך מכסה את הממצאים של הביקורת ההנדסית (`audit/verification-cff685e`, ‏`docs/audit/SEARCH_ENGINE_AUDIT.md`)
ושל ההערכה (`evaluation-suite`, ‏`evaluation/baseline-g5/findings.md` ו-`live/README.md`).
שתי הבדיקות נעשו על `cff685e`. ענפי הביקורת וההערכה לא מוזגו לענף המוצר, וציפיות ההערכה לא שונו.
ההערכה החוזרת (`evaluation-suite` ‏`2b766c2`, ‏`evaluation/after-g6/`) נעשתה על `abc5a66`, והכרעתה: **PASS WITH
LIMITATIONS**. התיקונים שבאו אחריה והמגבלות שנשארו מפורטים בסעיף [אחרי ההערכה החוזרת](#אחרי-ההערכה-החוזרת-after-g6).

**סטטוסים:**
- FIXED: תוקן בסבב הזה, עם בדיקת רגרסיה.
- ALREADY_FIXED: היה תקין כבר לפני הסבב.
- DEFERRED: נדחה במכוון, עם נימוק.
- SPEC_CONFLICT: סתירה באפיון. ההכרעה נשארת לבעלת המוצר.
- BLOCKED: דורש אישור או משאב שאין לי (תקציב, ענן, נתונים).

**הסתייגות כללית:** תיקון שנעשה בפרומפט בלבד (מסומן "פרומפט") נבדק offline על מבנה הפרומפט, אבל לא נמדד
בריצה חיה. ריצה חיה דורשת אישור תקציב נפרד. לכן ההשפעה שלו על המספרים של `live/README.md` עדיין לא ידועה.

## אמינות מסחרית ושכבת התשובה

| ממצא | סטטוס | מה נעשה | ראיה |
|---|---|---|---|
| G5-F4 / C1 / P3: כרטיס עם SKU של וריאנט אחד ומחיר של אחר | FIXED | הכרטיס נבנה מהווריאנט המומלץ עצמו (`_variant_card`): id, ‏sku, צבע, מידה ומחירים מאותו SKU | `test_the_card_is_the_recommended_sku_not_the_representative_one` · ‏600c1b7 |
| G5-F5 / C2 / C11 / P4: מחיקה לפי שם, כרטיס יתום, ספירה לא עקבית | FIXED | הפסקאות מצהירות על refs של מוצרים (`segments[].products`). המחיקה והכרטיסים הולכים לפי ref ולא לפי שם. ספירה אחרי מחיקה מפילה ל-fallback | `test_a_deleted_paragraph_removes_its_card_by_ref…`, ‏`test_deleting_a_product_paragraph_under_a_count_falls_back`, ‏`test_an_ineligible_product_is_traced…by_ref_not_by_name` |
| G5-F6 / C3 / P6: מספרי חנות בטקסט חופשי עוקפים בדיקה | FIXED | נחסמים: מחיר בלי ₪ אחרי מילת מחיר, מספר שהוא מחיר במלאי, מלאי בטקסט חופשי ("נשארו", "יחידות אחרונות"), ספירות בספרות ובמילים שלא תואמות לתוצאה, אחוז הנחה, ערך של מוצר אחר בפסקה של מוצר זה (`value_of_other_product`). מספרים של הלקוח (תקציב, מידה) מותרים. מספר לא מוסבר אחר הוא signal ולא חסימה | `tests/test_grounding_policy.py` (14), ‏`tests/test_injection.py` · ‏7c64475 |
| G5-F11 / C4: ‏`value_not_in_text` חוסם טקסט תקין (13/25 מה-fallback) | FIXED | הסימון הומר ל-signal שלא חוסם (גם `claim_span_missing` ו-`raw_number`). הבדיקות התוכניות של הערך עצמו נשארו וחוסמות | `test_grounding_policy.py::…value_not_in_text…` |
| G5-F7: המבקר פספס טענת היקף | FIXED (פרומפט מבקר) | ב-`g6-a1`, ‏`incomplete_scope` כולל "רק/אין" על זמינות, ו-`catalog_fact_without_tool` כולל טענות "לא נמצא" על מידות, צבעים, מותגים וחלופות. המבקר נשאר הסתברותי | `audit.py` ‏AUDIT_PROMPT_VERSION=g6-a1 |
| G5-F8 / C5 / C6 / P5: ה-fallback מציג חלקי כמלא או הודעת תקלה | FIXED | יש fallback נפרד לכל מצב. **אין התאמה:** "לא מצאתי…" עם התנאים שזוהו. **דרישת טקסט לא אומתה:** אין רשימה, ויש הסבר ישר. **get_products:** פרטים עדכניים. **תקלה טכנית:** טקסט טכני נפרד. **לא הובן:** בקשת הבהרה. **מספר שלא נבדק בחיפוש:** הסתייגות מפורשת | `test_fallback_never_shows_products_when_a_text_requirement_is_pending`, ‏`test_grounding_policy.py` (no-match, clarify, technical, caveat) |
| A2 / P11: פער בין תיעוד לקוד ב-reserve אחרי המבקר | FIXED | יש כעת finalize חי שני אחרי המבקר (`changed_during_verification`), ולכן `_FINALIZE_RESERVE` מתאר קוד שקיים | `grounding.py`, ‏600c1b7 |
| P9: עלות המבקר | FIXED חלקית / DEFERRED | המבקר **נשאר** בכל טקסט שהמודל כתב. בסבב after-G6, שער מילות המפתח (`_needs_audit`) הוחלף בתבניות קבועות של הקוד. פירוט בסעיף after-G6. מדידה חיה של התרומה: BLOCKED (תקציב) | `test_only_a_code_template_skips_the_audit…`, ‏`test_a_conversational_reply_written_by_the_model_goes_to_the_audit` |
| P10: ה-claims מנפחים את פלט הטיוטה | DEFERRED | לא שיניתי את פורמט הטיוטה בלי מדידה. שינוי כזה מחייב ריצה חיה | — |
| A1: מורכבות שכבת התשובה | DEFERRED | המבנה נשאר לפי ההנחיה (מבקר נשאר, בלי קריאת תיקון נוספת). החלקים שהוכחו כמזיקים (שמות, metadata) הוסרו | — |

## הבנת כוונה

| ממצא | סטטוס | מה נעשה | ראיה |
|---|---|---|---|
| G5-F2 / P1: צורך, סגנון ושימוש הופכים לחובה, ו"לא מצאתי" שגוי | FIXED (פרומפט) | `g6-p1`: חובה לפי הניסוח. מחיר מפורש תמיד חובה. צורך, אירוע, עונה וסגנון עוברים ל-semanticQuery ו-preferences, אלא אם הלקוח התעקש. "פחות משקל אחד" הוא מחיר | `prompt.py` כלל 2 · לא נמדד חי |
| G5-F9: שונות (כולל שאלת שיעורי הבית "לבנות") | FIXED (פרומפט) / BLOCKED (מדידה) | כלל 4: עדיפות לפרשנות סבירה שנאמרת במפורש על פני שאלה. שאלה רק כשאין פרשנות סבירה. בלי הנחת מגדר. בלי hardcoding של שאלות | `prompt.py` כלל 4 · מדידת שונות דורשת ריצה חיה |
| שאלות עקיפות ("קר לי בבוקר", "מתחילה לעבוד במשרד") | FIXED (פרומפט) | כלל 4: צורך עקיף הוא בקשת קנייה. המודל מסיק סוגי מוצר ומחפש עם semanticQuery | `prompt.py` |
| INTENT-011: ‏refine בלי חיפוש פעיל, ענפים ריקים | FIXED | כלל 3 בפרומפט. בקוד: refine בלי `activeSearch` נדחה, ומיצוי סבבים מוביל לבקשת הבהרה ולא להודעת תקלה | `test_refine_without_an_active_search_is_rejected…`, ‏`test_grounding_policy.py` (tool_round_limit → clarify) |
| F-1 / S2: ‏`size neq` נדחה | FIXED | ‏`neq` על מידה לפי האפיון. מוצר בלי מידה = unknown ולא התאמה. SQL ו-Eligibility זהים | `IntentNormalizerTests` (neq), ‏`R22SearchTests.Size_negation_and_season_suitability_match_the_independent_oracle` |
| C7 / S6: שתי משמעויות ל"עונה" | FIXED (הכרעת מוצר) | `attribute.season contains X` (X≠all_season) ממופה ל-`capability.supports_season`, כך ש-all_season נחשב מתאים לעונה. **בקשה למוצר עונתי ייעודי** ("ייעודי לקיץ", "רק לחורף", "דווקא לקיץ", "עונתי") שומרת על התג המדויק, ואז all_season לא נחשב | אותו מבחן oracle + ‏`IntentNormalizerTests` (`A_request_for_a_dedicated_seasonal_product_keeps_the_exact_season_tag`) |
| G5-F10 / C8 / P12: ‏sourceText מאמת מילים | FIXED חלקית | נחסמים: ציטוט קצר מדי, מידה שלא מופיעה בציטוט, וציטוט שלילי ("לא שחור") לתנאי חיובי על צבע, מידה ומותג | `IntentNormalizerTests` (quote checks) |
| C9: ציטוט מהודעה קודמת בחיפוש חדש | DEFERRED | הכלל בפרומפט בלבד. המקור (`origin`) גלוי ב-trace. אכיפה בקוד מחייבת להגדיר "חיפוש חדש" מול "המשך", ולא הספקתי בלי סיכון לרגרסיה | — |
| G5-F14 / S4: ‏`expand` על מאפיין רשימה | FIXED (הכרעת מוצר) | ‏`expand` על `contains`/`contains_any` שומר את הערכים הקודמים ומוסיף את החדשים (`contains_any`). ‏`contains_all` לא מורחב, כי זה מצמצם. הפרומפט: "גם X" = expand | `Expanding_a_list_attribute_keeps_the_previous_values_and_adds_the_new_ones` |
| RESILIENCE-022: "משקל" כמשקל | FIXED (פרומפט) | הערה מפורשת: "פחות/עד משקל אחד" = מחיר | `prompt.py` |
| מותג או מידה שלא קיימים (INTENT-032/033) | FIXED | הם נשארים תנאי חובה, בלי ריכוך שקט. מידה שלא קיימת: "לא מצאתי" עם התנאים שזוהו. מותג שהמודל שלח כטקסט חופשי: "לא הצלחתי לאמת", בלי רשימה. במקום הודעה כללית, בלי המצאת חלופות | `test_grounding_policy.py` (no-match quotes), ‏`test_fallback_never_shows_products_when_a_text_requirement_is_pending` |

## "לא נמצא" וחלופות

| ממצא | סטטוס | מה נעשה |
|---|---|---|
| G5-F3 / P2: חלופות שלא קיימות | FIXED | המודל לא מבטיח חלופות ולא קובע מה החנות מוכרת אחרי no_matches (פרומפט + מבקר). ה-fallback מציע לשנות תנאי אחד בלי להמציא מוצר |
| G5-F13: ‏relativePrice ו-alternatives | DEFERRED | לא מומש. ההנחיה אסרה מנגנון חיפוש-חוזר מורכב. "לא מצאתי" ישר עדיף על חלופה לא בדוקה |
| G5-F12: טענות מאפיין בלי בדיקה חוזרת חיה | DEFERRED | המבקר בודק טענות מאפיין מול תוצאת הכלי של אותו תור. בדיקה חוזרת חיה של מאפיינים היא הרחבה של finalize, ונדחתה |

## המשכיות שיחה

| ממצא | סטטוס | מה נעשה | ראיה |
|---|---|---|---|
| CONVERSATION-009 / SUPP-14: "תודה" או פרטי מוצר אחד מחליפים את רשימת ההפניות | FIXED | Python מחזיר `displayedList=replace|keep`. רק רשימה חדשה מחיפוש מחליפה. ‏.NET שומר את הקודמת בכל מקרה אחר, בסדר התצוגה | `Only_a_new_search_list_replaces_the_products_the_customer_can_refer_to`, ‏`test_a_thank_you_keeps_the_active_search…` |
| A4: מצב השיחה מגיע מהלקוח | FIXED | ‏.NET מחזיק את המצב בשרת, לכל בעלים. הלקוח שולח רק טקסט ו-clientMessageId. שדות נוספים נזרקים | `Context_sent_by_the_client_is_ignored_the_server_builds_it`, ‏`Another_owner_cannot_read_or_write…` |

## אבטחה וחשיפה

| ממצא | סטטוס | מה נעשה | ראיה |
|---|---|---|---|
| C10 / P13: ה-trace בתשובה | FIXED | ה-trace לא נקרא ב-.NET (`AiChatResponse` בלי trace) ולא יוצא לדפדפן. החוזה הציבורי נעול בבדיקה | `The_public_json_has_exactly_the_documented_fields`, ‏`…public_reply_has_no_internal_data` |
| P13: ‏rate limit, ‏ID tokens, טוקן קבוע בייצור | FIXED | הגבלת קצב לבעלים ול-IP (429 + Retry-After). Google ID tokens בשני הכיוונים. ‏.NET לא עולה מחוץ ל-Development עם טוקן קבוע. Python לא עולה ב-Cloud Run (`K_SERVICE`) במצב static | `Ai_messages_are_rate_limited…`, ‏`DeploymentSafetyTests`, ‏`test_static_tokens_are_refused_on_cloud_run` |
| Prompt injection (§12) | FIXED (קוד + פרומפט) | תוכן כלים והודעות קודמות מסומנים כנתונים (`g6-p2`). בקוד: מודל ש"מציית" לתיאור מוצר זדוני לא מצליח לפרסם מחיר, הנחה או מלאי. כלי שלא ברשימה לא רץ. החוזה סגור (`extra=forbid`) ומוגבל באורך | `tests/test_injection.py` (11) |

## ביצועים ודירוג

| ממצא | סטטוס | נימוק |
|---|---|---|
| P7: משקלי דירוג בלי בסיס אמפירי | DEFERRED | ההנחיה אסרה שינוי משקלים שרירותי |
| P8: תיוג ו-embedding ל"שימוש" | BLOCKED | שינוי נתונים או אינדקס מחייב אישור. ההנחיה: לא לשנות קטלוג ואינדקס פעיל |
| A3 / P14: ‏.NET טוען את ה-Registry בכל קריאה | DEFERRED | נמדד כעשרות ms לתור. ‏Python כבר שומר אותו ב-cache לפי `schemaVersion` |
| מדידה לפי שלב (§13) | FIXED | ה-trace כולל זמן לכל קריאת מודל ולכל כלי (prepare, embed, search), זמני finalize, ו-`timingsMs` של checks, ‏finalize ו-audit. יש גם טוקנים, cache ועלות. שורת לוג אחת לתור, בלי תוכן לקוח | `test_search_then_answer…` (timingsMs) |

## סתירות אפיון (מההערכה, §6)

| # | סטטוס | הערה |
|---|---|---|
| S1: ‏`in` על שדה מספרי | FIXED (הכרעת מוצר) | החוזה לא הורחב. הדחייה מסבירה למודל איך לבטא את זה ב-OR (ענף לכל ערך) או בטווח. הפרומפט אומר זאת מראש. בדיקה: `Numeric_in_is_not_added_and_the_rejection_says_how_to_use_or` |
| S2: ‏size neq | FIXED | לפי האפיון (F-1) |
| S3: ‏eq+eq סותרים, 200 מול 422 | FIXED (הכרעת מוצר) | ‏422 נשאר בכלי הפנימי. השגיאה חוזרת למודל כניתנת לתיקון. הפרומפט: להסביר במילים פשוטות אילו שני תנאים סותרים, ולשאול מה להשאיר. בדיקה: `test_contradictory_conditions_end_in_a_natural_question_not_an_error` |
| S4: ‏expand על רשימה | FIXED (הכרעת מוצר) | ראו G5-F14 |
| S5: "כחול" לבד, קוד מול משפחה | FIXED (הכרעת מוצר) | צבע כללי (קוד שהוא גם משפחה: blue, ‏white…) הופך ל-`color_family`, כולל ב-neq וב-get_products. גוון בשם (navy, ‏turquoise) נשאר מדויק. "בדיוק"/"דווקא" בציטוט שומרים על הקוד המדויק. רשימה שיש בה גוון נשארת מדויקת כולה. ה-oracle העצמאי עודכן. **שינוי מכוון בהתנהגות:** ציפיות החבילה ל-`color=blue` (CONVERSATION-001/020) כבר לא מתאימות להכרעה | `A_general_color_means_its_whole_family…` (unit), ‏`A_named_shade_is_exact_and_a_general_color_is_its_whole_family` (R2.2) |
| S6: ‏season מול all_season | FIXED (הכרעת מוצר) | אושר: all_season מתאים לכל עונה כשהבקשה היא התאמה לשימוש בעונה. בקשה למוצר עונתי ייעודי נשארת על התג המדויק (ראו C7) |

## אחרי ההערכה החוזרת (after-G6)

ההערכה רצה על `abc5a66`. התיקונים כאן ממוקדים ולא משנים את הארכיטקטורה: אין שכתוב, אין שינוי מודלים,
‏Embeddings או דירוג, אין קריאות AI נוספות, והמבקר לא שונה. לא הורצה הערכה חיה חוזרת (צריך אישור תקציב). לכן ההשפעה על
שיעור ה-fallback לא נמדדה.

| ממצא (סעיף בדוח) | סטטוס | מה נעשה | ראיה |
|---|---|---|---|
| §4.3: שער המבקר בשיחה מבוסס מילים | FIXED | אין רשימת מילים. בטיוטה יש שדה `conversational` (‏greeting / thanks / capabilities / out_of_scope / none). כשהוא מסומן, ה-action מתאים, ואין בתור מוצרים, טענות או כלי, הקוד שולח **טקסט קבוע משלו** ולא את הטקסט של המודל. כך זו קריאת מודל אחת, בלי מבקר. כל טקסט חופשי אחר (respond, ‏clarify, ‏unsupported, הבהרה, הסבר, סירוב מותאם) עובר למבקר. סימון שלא מתאים לתור (למשל "thanks" אחרי חיפוש) נשאר בטקסט המודל, ועובר למבקר | `test_only_a_code_template_skips_the_audit…`, ‏`test_free_conversational_text_is_audited_even_without_any_store_word`, ‏`test_a_template_kind_on_a_turn_that_is_not_pure_conversation_is_ignored_and_audited`, ‏`test_a_conversational_reply_written_by_the_model_goes_to_the_audit` (כולל "נתפרים בעבודת יד" ו"באיזו מידה?") · פרומפט `g6-p4` |
| §3, §4.1, המלצה 2: "ולכן אלה לא המלצות" כשכל התנאים מתקיימים | FIXED | ה-fallback אומר מה נבדק: "מצאתי N מוצרים שעומדים בכל התנאים שבדקתי (…)". מה שלא נבדק נאמר בשמו: העדפה ("לא סיננתי לפי …, כי זו העדפה ולא תנאי"), תנאי שלא אומת לכל מוצר, התאמה לפי תיאור ("ולא בדקתי אותה כתנאי"), ומספר שלא נכנס לחיפוש. מוצר מתאים לא מוצג כלא מתאים, והתאמה שלא נבדקה לא מוצגת כמאומתת. ניסוח ביחיד כשמוצג מוצר אחד | `test_a_fallback_list_that_passed_every_checked_condition_is_not_called_unverified`, בדיקת ההעדפה ב-`test_grounding.py` |
| §4.1: פסילה גורפת, 7 תרחישים ב-3/3 | FIXED חלקית / DEFERRED | **בדקתי את ה-traces.** נמצאו שני באגים מקומיים ותוקנו: (1) `unknown_ref` על `c1.category`/`c1.name` כראיה, אף שהשדות האלה מופיעים בכל מוצר שהמודל ראה. זה 7 מתוך 8 ממצאי `unknown_ref`, והוא הפיל את SEMANTIC-004 ב-3/3. (2) `count_after_removal` נבדק על הטקסט המרונדר, כך ש-`{{count.eligible}}` (מספר נכון גם אחרי מחיקה) נקרא כ"מצאתי 8" והפיל את INTENT-021 ב-2 חזרות. על אותן טיוטות, 5 התורות האלה עוברות עכשיו את בדיקות הקוד. **השאר (DEFERRED):** ממצאי מבקר `incomplete_scope` / `need_mismatch_hidden` / `wrong_number` שסומנו חוסמים ב**פסקת הפתיחה** או כ-`segmentRemovable=false` (‏finding_not_removable ‏26, ‏opening_removed ‏7). מחיקת פסקה לא יכולה לטפל בהם, כי הפתיחה היא המסגרת של התשובה. כדי לטפל בהם צריך לשנות את המבקר (חומרה, הסרה) או את שכבת התשובה (סידור fallback לפי העדפה, פתיחה שלא תלויה בספירה). זה מחקר עם מדידה חיה, ולא תיקון מקומי | `test_a_claim_citing_the_product_category_as_evidence_is_not_an_unknown_ref`, ‏`test_deleting_a_product_paragraph_under_the_eligible_count_placeholder_keeps_the_answer` |
| §4.4, P3: הודעה פנימית בכותרת השגיאה הציבורית | FIXED | ‏5xx מחזיר כותרת כללית ("The service is temporarily unavailable. Please try again."), עם `code` ו-`correlationId` כמו קודם. ההודעה הפנימית נכתבת ללוג עם ה-correlationId. החוזה (שמות השדות וערכי `code`) לא השתנה | `An_ai_failure_is_a_503_that_saves_nothing_and_frees_the_conversation` |
| §4.4: מחיר שלם בלי ₪ ("עולה בערך 280") | FIXED | מילת מחיר (עולה, במחיר, המחיר, יעלה, עלותו…) ואחריה מילות הסתייגות (בערך, כ-, בסביבות, רק, קצת פחות מ-, של…) ואז מספר: נחסם כ-`raw_price`. מידות, אורך ומספרים של הלקוח (תקציב) לא נחסמים | `test_a_hedged_price_without_a_currency_sign_is_caught`, ‏`test_sizes_and_the_customers_numbers_are_not_mistaken_for_hedged_prices` |
| §4.4, ‏ATTRIBUTE-034: ‏S6 | FIXED (הכרעת מוצר) | ראו C7 / S6 למעלה | `A_request_for_a_dedicated_seasonal_product_keeps_the_exact_season_tag` |
| §4.4: ניסוח ("היועץ הממוען") | FIXED חלקית | ברכה, תודה, יכולות וסירוב הם עכשיו טקסט קבוע. טקסט חופשי נשאר אחריות המודל | — |

### מגבלות מוצר שנשארו (לפי דוח ההערכה)

| מגבלה | מקור | למה לא טופלה |
|---|---|---|
| שיעור fallback ‏34.6% (יעד 10%) | §4.1 | מעבר לשני הבאגים שתוקנו, השאר נובע ממדיניות המבקר. ראו למעלה. דורש מחקר ומדידה חיה |
| ‏fallback לא מסודר לפי העדפה (INTENT-027: ‏309.90 לפני 209.90) | §4.1 | שינוי דירוג. מוקפא |
| "משהו אלגנטי" ו"לחתונה של חברה": חובה מומצאת (style, קהל) | §4.2 | הבנת המודל. הפרומפט כבר אוסר. תיקון נוסף דורש מדידה חיה |
| ‏INTENT-022: "צריך שלושה" (מלאי ≥3) לא יושם | §4.2 | אין תנאי מלאי בחוזה. הרחבת יכולת |
| ‏CONVERSATION-005: פרשנות "לבנות" לא נאמרה ללקוח | §4.2 | התנהגות מודל. הכלל בפרומפט קיים |
| מסנן מבצע (INTENT-030) | §6 | לא קיים. הרחבת יכולת |
| חלופות מאומתות, הרפיה מבוקרת, ‏relativePrice | §6 | לא קיים. הרחבת יכולת |
| בדיקה חוזרת חיה של מאפיינים חופשיים (G5-F12) | §6 | לא קיים. 0 שגיאות מאפיין במדגם |
| אכיפת מקור ציטוט מהודעה קודמת (C9) | §6 | בפרומפט בלבד |
| ‏S5 ברשימה מעורבת (`[navy, blue]` נשאר מדויק) | §4.4 | לפי ההכרעה: רשימה שיש בה גוון נשארת מדויקת כולה |
| שלילה מחוץ לציטוט ("תיק לא שחור" עם הציטוט "שחור") | §4.4 | ‏probe בלבד. הבדיקה רואה רק את הציטוט |
| ‏REG-F4: "כמה הן עולות בכל צבע?" הוביל לחיפוש שם | §4.4 | התנהגות מודל |
| ‏rate limit בזיכרון לכל instance | §6 | לא מגן בריבוי instances. דורש מאגר משותף |
| ‏IAM ו-ID tokens אמיתיים ב-GCP | §6 | לא נבדקו בפריסה. הבדיקות משתמשות בטוקנים מדומים |
| ‏GCS signed URLs, רשימת שיחות ומחיקה | §6 | לא פעילים |

## מה עדיין לא ידוע

- **שיעור ה-fallback אחרי התיקונים:** ב-after-G6 הוא היה 34.6% (בבסיס 25.5%, יעד עד 10%), ו"לא מצאתי" שגוי היה
  אפס. שני הבאגים המקומיים תוקנו, אבל המספר החדש נקבע רק בריצה חיה, שלא הורצה.
- **השונות בשאלת שיעורי הבית**: תלויה במודל. נמדדת רק בריצה חיה.
- **50 תרחישי הקבלה הסודיים**: לא נבדקו, ולא נעשתה התאמה לשאלות ההערכה.
