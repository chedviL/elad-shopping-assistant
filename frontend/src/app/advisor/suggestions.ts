import { IconName } from '../shared/icon';

/**
 * Requests that show what the advisor and this catalog really handle: exact conditions, a budget with an exclusion, a
 * need, an occasion, a use and a season. Taken from the earlier vetted suggestions and from recorded runs of the real
 * advisor (ai-service/evals/g7_advisor), worded without ambiguity ("בצבע לבן", not "לבנות").
 */
export const SUGGESTIONS: readonly { text: string; label: string; icon: IconName }[] = [
  { text: 'נעלי ספורט בצבע לבן, במידה 38, עד 300 ₪', label: 'חיפוש מדויק', icon: 'target' },
  { text: 'חולצה למשרד, לא שחורה, עד 200 ₪', label: 'לפי תקציב', icon: 'tag' },
  { text: 'משהו נוח ליום עבודה ארוך', label: 'לפי צורך', icon: 'sparkles' },
  { text: 'שמלה לאירוע ערב', label: 'לאירוע', icon: 'calendar' },
  { text: 'תיק גב לעבודה עם תא למחשב', label: 'לפי שימוש', icon: 'briefcase' },
  { text: 'מעיל חם עם ברדס במידה L', label: 'לעונה', icon: 'snowflake' },
];
