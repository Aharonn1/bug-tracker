using System.ComponentModel.DataAnnotations.Schema;

namespace MyBackendApi.Models.Entities;

// דוח-הסבר AI אחד לכל חודש (Year+Month כמפתח מורכב) - נוצר פעם אחת מתוך
// AzureHealthMonthlyDto (סיכום מספרי, לא סדרות-זמן גולמיות) ואז נשמר
// לצמיתות, בדיוק אותו עיקרון כמו AutoRcaReport על תקרית: לחיצה חוזרת על
// "הסבר את החודש" מציגה את מה שכבר נוצר, בלי לשלם שוב ל-AI. "הסבר מחדש"
// מפורש דורס את השורה. לא יורשת מ-AuditableEntity בכוונה - בדיוק כמו
// AzureAlertOccurrence - זהו סיכום חוצה-לקוחות, לא נתון עסקי מבודד-לקוח;
// הגישה מוגבלת ברמת ה-Controller (SiteAdmin בלבד)
[Table("AzureHealthNarratives")]
public class AzureHealthNarrative
{
    public int Year { get; set; }

    public int Month { get; set; }

    public string Narrative { get; set; } = string.Empty;

    public DateTime GeneratedAt { get; set; }
}
