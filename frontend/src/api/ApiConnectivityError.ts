// נזרק כשהכשל הוא תקשורתי/תשתיתי (אין חיבור לרשת, או השרת/הענן החזיר 5xx) -
// לא כשמשתמש הקליד סיסמה שגויה. מאפשר להבחין בין "זו אשמתך" ל"זו אשמתנו"
// כדי להציג הודעה כנה למשתמש ולדווח בשקט על הכשלים שדורשים תשומת לב שלנו
// traceId - מזהה המעקב של הבקשה, שלפיו מוצאים אותה בלוגים של השרת
export class ApiConnectivityError extends Error {
  readonly traceId?: string;

  constructor(message: string, traceId?: string) {
    super(message);
    this.traceId = traceId;
  }
}
