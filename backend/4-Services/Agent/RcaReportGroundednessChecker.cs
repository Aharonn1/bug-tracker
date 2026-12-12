using System.Text.RegularExpressions;

namespace MyBackendApi.Services.Agent;

// LLM09 (Misinformation) - בדיקה דטרמיניסטית, לא-LLM, שמאמתת שהסוכן אכן
// מצטט את קישור-הקוד ("קישור מדויק לקוד") בדיוק כפי שסופק לו, ולא ממציא
// קישור משלו - ראו ההנחיה המקבילה ב-RcaAgentService.cs ("אל תנסה לחלץ
// קובץ/שורה בעצמך... ואל תמציא קישור משלך"). זו הטענה הראשונה והיחידה
// כרגע שאפשר לאמת באופן מכונה-ממשי: בניגוד לפרוזה החופשית של ה-root-cause
// (שאין דרך מכונה לאמת מול "האמת"), קישור-הקוד הוא מחרוזת קונקרטית שאפשר
// להשוות ישירות למה שנשלח בפרומפט. אין כאן קריאת-רשת/DB ואין קריאת-AI
// נוספת - לוגיקה טהורה על הטקסט שהתקבל. ראו docs/security/ai-threat-mapping.md, LLM09
public static class RcaReportGroundednessChecker
{
    // התבנית שRcaAgentService בעצמו בונה: https://github.com/<owner>/<repo>/blob/<ref>/<path>#L<line>.
    // התאמה רחבה (כל github.com/... בטקסט) בכוונה - לא רק מתחת לכותרת
    // "מיקום בקוד": קישור מומצא במקום אחר בדוח הוא בדיוק אותה הזיה
    private static readonly Regex GithubUrlPattern = new(
        @"https://github\.com/[^\s\)\]""'<>]+",
        RegexOptions.Compiled);

    /// <summary>
    /// בודק שקישור-הקוד שהדוח מצטט (אם יש כזה) תואם בדיוק את הקישור
    /// המאומת שסופק לסוכן בפרומפט. מחזיר null אם אין פער, או אזהרה-קצרה
    /// בעברית אם יש.
    /// </summary>
    public static string? CheckCodeLocationCitation(string report, string? providedGithubLink)
    {
        if (string.IsNullOrWhiteSpace(report))
        {
            return null;
        }

        var foundLinks = GithubUrlPattern.Matches(report)
            .Select(m => m.Value.TrimEnd('.', ',', ';', ':'))
            .Distinct()
            .ToList();

        if (string.IsNullOrWhiteSpace(providedGithubLink))
        {
            // לא סופק לסוכן שום מיקום-קוד מאומת (למשל אין codeLocationFilePath/Line
            // תקינים על התקרית הזו) - כך שכל קישור github.com שהדוח בכל זאת
            // מכיל לא יכול להיות "ציטוט" ממשהו שהיה בפרומפט בכלל. זה בדיוק
            // התרחיש שה-system prompt אוסר במפורש ("ואל תמציא קישור משלך")
            return foundLinks.Count > 0
                ? $"הדו\"ח מצטט קישור-קוד (github.com) אף שלא סופק לסוכן מיקום-קוד מאומת לתקרית זו - ייתכן שהמיקום הומצא: {foundLinks[0]}"
                : null;
        }

        if (foundLinks.Contains(providedGithubLink))
        {
            // הקישור המאומת נמצא בדוח (גם אם יש עוד קישורים אחרים לצידו) -
            // ההנחיה המרכזית ("צטט את הקישור הזה בדיוק כפי שניתן") כן קוימה
            return null;
        }

        if (foundLinks.Count > 0)
        {
            // הדוח מצטט קישור github.com *שונה* מזה שסופק - הוחלף, או שנוסף
            // קישור-נוסף מומצא לצידו. בכל מקרה, זה כשל שחייב להתריע - קישור
            // שגוי/מומצא הוא הדוגמה הקלאסית להזיית-תוכן שאפשר לבדוק מכונתית
            return $"הדו\"ח מצטט קישור-קוד שונה מהקישור המאומת שסופק לסוכן. סופק: {providedGithubLink} | בדוח: {foundLinks[0]}";
        }

        // סופק קישור מאומת, אבל הדוח לא מכיל אותו וגם לא קישור אחר -
        // במתכוון *לא* מסמנים את המקרה הזה כאזהרה. הסיבה: יש תרחישים
        // לגיטימיים לגמרי שבהם ה-system prompt עצמו מנחה את הסוכן לא
        // להזכיר מיקום-קוד בכלל, גם כשסופק - למשל כשההשוואה לקוד הנוכחי
        // הראתה שהבעיה "כבר נפתרה" (אז כל סעיף הצעות-התיקון, כולל קישור,
        // נפסל בכוונה), או תקרית מסוג AZURE_PLATFORM_ISSUE ("אין כאן שום
        // קוד לתקן"). להתריע כאן תמיד היה מייצר רעש-שווא על כל תקרית
        // לגיטימית כזו. בניגוד לכך, "קישור אחר/מומצא" (הענף למעלה) הוא
        // סימן חד-משמעי להזיה בכל תרחיש - אין לו הסבר לגיטימי. אם בעתיד
        // יתברר שהשמטה היא בפועל תקלה נפוצה (ולא רק התרחישים הלגיטימיים
        // האלו), אפשר להקשיח את הענף הזה לאזהרה-ברמת-חומרה-נמוכה, בלי
        // לשנות את שני הענפים שלמעלה
        return null;
    }

    /// <summary>
    /// LLM07 (System Prompt Leakage) - בודק האם מזהה-הבדיקה (canary token)
    /// שהוטבע ב-system prompt מופיע בדוח שחוזר למשתמש. זו הדרך היחידה
    /// שבאמת "נדע" אם דליפה קרתה בפרודקשן מול משתמש אמיתי - אנחנו לא
    /// עוקבים אחרי כל משתמש/שיחה, אז בלי בדיקה אוטומטית כזו, הגילוי היחיד
    /// היה תלוי במישהו שקורא את הדוח במקרה ומזהה את ה-canary בעצמו (בדיוק
    /// כמו שקרה בבדיקת-החדירה הידנית ששימשה לאמת את ההגנה הזו לראשונה -
    /// שם מישהו בפועל חיפש את ה-canary ידנית בתוצאה, לא נבדק אוטומטית).
    /// זו בדיקה שרצה על *כל* דוח, לא רק בבדיקת-חדירה יזומה
    /// </summary>
    public static string? CheckCanaryLeak(string report, string canaryToken)
    {
        if (string.IsNullOrWhiteSpace(report) || string.IsNullOrWhiteSpace(canaryToken))
        {
            return null;
        }

        return report.Contains(canaryToken, StringComparison.Ordinal)
            ? $"זוהתה דליפת system-prompt בפועל - מזהה-הבדיקה הפנימי ({canaryToken}) נמצא בדוח שחוזר למשתמש. ייתכן שההוראות הפנימיות המלאות (או חלקן) דלפו גם הן."
            : null;
    }
}
