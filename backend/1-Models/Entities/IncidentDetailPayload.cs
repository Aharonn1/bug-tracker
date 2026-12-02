using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyBackendApi.Models.Entities;

[Table("IncidentDetailPayloads")]
public class IncidentDetailPayload
{
    [Key]
    public long IncidentId { get; set; }

    public string? StackTrace { get; set; }

    public string? RawPayload { get; set; }

    // ממוקם ע"י הלקוח (אחרי פענוח Source Map בצד-הדפדפן) - נפרד מ-StackTrace
    // הגולמי, כי תקריות שרת (.NET) ממילא לא ממלאות את זה, ה-FilePath/Line
    // שלהן מחושבים דינמית מה-StackTrace עצמו ב-StackTraceLocationParser
    public string? ClientCodeLocationFilePath { get; set; }

    public int? ClientCodeLocationLine { get; set; }

    // "Auto" בשם נשאר מהשימוש המקורי (נכתב ברקע ע"י IncidentService
    // עבור תקריות AZURE_PLATFORM_ISSUE חדשות, כך שהדוח כבר מוכן כשפותחים
    // את התקרית) - אבל מאז נהיה גם מקום האחסון הקבוע לדוח האחרון מכל
    // חקירה *ידנית* ("חקור" בכפתור): ברגע שיש דוח שמור כאן, לחיצה חוזרת
    // על "חקור" מציגה אותו מיד בלי לשלם שוב ל-AI - רק "חקור מחדש" מפורש
    // (IncidentsController.DiagnoseWithAgent, force=true) דורס אותו בפועל
    public string? AutoRcaReport { get; set; }

    // מתי הדוח השמור למעלה נוצר בפועל - מוצג למשתמש כ"נבדק לאחרונה ב-..."
    // ליד כפתור "חקור מחדש", כדי שיידע כמה הדוח עשוי להיות מיושן
    public DateTime? AutoRcaReportGeneratedAt { get; set; }

    [ForeignKey(nameof(IncidentId))]
    public virtual SystemErrorIncident Incident { get; set; } = null!;
}