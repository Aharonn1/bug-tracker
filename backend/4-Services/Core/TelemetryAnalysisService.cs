using MyBackendApi.Models.DTOs.Telemetry;

namespace MyBackendApi.Services.Core;

public class TelemetryAnalysisService
{
    // חלק מהלקוחות עובדים דרך רשת סלולרית, ושם 50-300ms וכשל בודד הם מצב רגיל.
    // Red פותח תקרית למשרד, אז הוא שמור לחיבור שבאמת קשה לעבוד איתו
    private const int MinPingFailures = 2;
    private const double SlowLatencyMs = 400;
    private const double UnusableLatencyMs = 1000;
    // הרבה מתחת ל-SlowLatencyMs, כדי להאשים את עצמנו רק כשההפרש ברור
    private const double FastExternalLatencyMs = 200;

    // false גם כשהאבחנה צהובה בגלל המחשב עצמו (מעבד, תצוגה, זיכרון)
    public static bool IsNetworkProblem(ClientTelemetryProbeDto dto) =>
        dto.PingFailures >= MinPingFailures || dto.LatencyMs >= SlowLatencyMs;

    public TelemetryDiagnosticReport AnalyzeClientMetrics(ClientTelemetryProbeDto dto)
    {
        // 0. Google עונה מהר ובלי כשלים, ורק אלינו איטי או מנותק: האינטרנט של
        // הלקוח תקין, ואסור לשלוח אותו לבדוק את הראוטר
        var internetIsFine = dto.ExternalPingFailures == 0 && dto.ExternalLatencyMs < FastExternalLatencyMs;
        var unusable = dto.PingFailures >= MinPingFailures || dto.LatencyMs > UnusableLatencyMs;
        if (internetIsFine && (unusable || dto.LatencyMs >= SlowLatencyMs))
        {
            return new TelemetryDiagnosticReport(
                StatusColor: unusable ? "Red" : "Yellow",
                SummaryTitle: "האתר שלנו מגיב לאט כרגע",
                ActionableRecommendation: "בדקנו גם מול Google, והאינטרנט שלך תקין. האיטיות היא כנראה אצלנו, ואין צורך לבדוק את הראוטר או להתקשר לספק. "
                    + (unusable ? "התקלה דווחה אלינו אוטומטית." : "אפשר להמשיך לעבוד כרגיל."),
                IsIssueLocalToClient: false,
                IsFixableByRestart: false
            );
        }

        // 1. זיהוי ניתוקים בפועל (Packet Loss) - עדיפות עליונה, כי זה חמור מאיטיות רגילה
        // ומקורו כמעט תמיד בספק האינטרנט (ISP), לא במחשב או בראוטר המקומי
        if (dto.PingAttempts > 0 && dto.PingFailures >= MinPingFailures)
        {
            var lossPercent = (int)Math.Round(100.0 * dto.PingFailures / dto.PingAttempts);
            return new TelemetryDiagnosticReport(
                StatusColor: "Red",
                SummaryTitle: "זוהו ניתוקים חוזרים בחיבור האינטרנט",
                ActionableRecommendation: "מתוך " + dto.PingAttempts + " ניסיונות תקשורת, " + dto.PingFailures + " נכשלו לגמרי (כ-" + lossPercent + "% אובדן חבילות). זו לרוב בעיה אצל ספק האינטרנט (ISP) ולא רק איטיות רגילה - מומלץ לבדוק את קו האינטרנט או לפנות לספק.",
                IsIssueLocalToClient: true,
                IsFixableByRestart: false
            );
        }

        // 2. שיהוי חריג ברשת. לפי הזמן שנמדד בלבד: EffectiveConnectionType הוא
        // הערכה של הדפדפן, ו-"3g" מופיע גם בחיבור סלולרי שעובד היטב
        if (dto.LatencyMs > UnusableLatencyMs)
        {
            return new TelemetryDiagnosticReport(
                StatusColor: "Red",
                SummaryTitle: "חיבור האינטרנט איטי מאוד",
                ActionableRecommendation: "זמן התגובה לשרת הוא " + (int)dto.LatencyMs + "ms, ופעולות עלולות להיכשל. בחיבור סלולרי כדאי לעבור למקום עם קליטה טובה יותר; ברשת משרדית כדאי לבדוק את ה-Wi-Fi או את הראוטר.",
                IsIssueLocalToClient: true,
                IsFixableByRestart: false
            );
        }

        // 3. רשת איטית שעדיין אפשר לעבוד איתה
        if (dto.LatencyMs >= SlowLatencyMs)
        {
            return new TelemetryDiagnosticReport(
                StatusColor: "Yellow",
                SummaryTitle: "החיבור לאינטרנט איטי כרגע",
                ActionableRecommendation: "אפשר להמשיך לעבוד כרגיל, אבל טעינה ושמירה עשויות לקחת כמה שניות (זמן תגובה: " + (int)dto.LatencyMs + "ms).",
                IsIssueLocalToClient: true,
                IsFixableByRestart: false
            );
        }

        // 4. זיהוי מחנק מעבד/זיכרון בדפדפן (Event Loop Lag גבוה)
        if (dto.ExecutionLagMs > 150)
        {
            return new TelemetryDiagnosticReport(
                StatusColor: "Yellow",
                SummaryTitle: "עומס כבד זוהה במחשב המקומי",
                ActionableRecommendation: "מעבד המחשב מגיב באיטיות חריגה. מומלץ לסגור לשוניות מיותרות בדפדפן ותוכנות פתוחות ברקע.",
                IsIssueLocalToClient: true,
                IsFixableByRestart: true
            );
        }

        // 5. זיהוי גימגום תצוגה (Frame Jank) - סימן אופייני לחיבור שולחן עבודה מרוחק איטי (RDP/Citrix)
        if (dto.FrameJankMs is > 100)
        {
            return new TelemetryDiagnosticReport(
                StatusColor: "Yellow",
                SummaryTitle: "זוהה עיכוב בתצוגה בעמדה זו",
                ActionableRecommendation: "המסך מגיב באיטיות חריגה (עיכוב פריים: " + (int)dto.FrameJankMs.Value + "ms). אם אתה מתחבר דרך שולחן עבודה מרוחק (RDP/Citrix) או VPN, ייתכן שהחיבור למחשב המרוחק הוא הגורם - כדאי לבדוק את איכות החיבור המרוחק.",
                IsIssueLocalToClient: true,
                IsFixableByRestart: true
            );
        }

        // 6. זיהוי חולשת חומרה מבנית - הסבר קבוע ולא רגעי, לכן לא ניתן לפתרון בהפעלה מחדש
        if (dto.HardwareConcurrency is <= 2 || dto.DeviceMemoryGb is <= 2)
        {
            return new TelemetryDiagnosticReport(
                StatusColor: "Yellow",
                SummaryTitle: "עמדה זו חלשה מבחינה חומרתית",
                ActionableRecommendation: "המחשב בעמדה זו מוגדר עם משאבי זיכרון/מעבד מוגבלים, מה שגורם לאיטיות קבועה ולא רק רגעית. מומלץ לפנות לאחראי ה-IT במשרד לבדיקת שדרוג העמדה.",
                IsIssueLocalToClient: true,
                IsFixableByRestart: false
            );
        }

        // 7. תקין
        return new TelemetryDiagnosticReport(
            StatusColor: "Green",
            SummaryTitle: "סביבת העבודה והרשת תקינות לחלוטין",
            ActionableRecommendation: "כל המדדים בעמדה שלך ירוקים (זמן תגובה לשרת: " + (int)dto.LatencyMs + "ms, עומס מעבד: " + (int)dto.ExecutionLagMs + "ms). המערכת מוכנה לעבודה מהירה.",
            IsIssueLocalToClient: false,
            IsFixableByRestart: false
        );
    }
}