using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MyBackendApi.Models.Common;

namespace MyBackendApi.Models.Entities;

[Table("SystemErrorIncidents")]
public class SystemErrorIncident : AuditableEntity
{
    [Key]
    public long IncidentId { get; set; }

    [Required]
    [MaxLength(64)]
    public string ErrorFingerprintHash { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string ErrorCode { get; set; } = null!;

    [MaxLength(50)]
    public string? CaseNumber { get; set; }

    [MaxLength(100)]
    public string? ExternalReferenceId { get; set; }

    [MaxLength(100)]
    public string? ClientStationId { get; set; }

    [MaxLength(100)]
    public string? UserId { get; set; }

    [Required]
    public string ErrorMessage { get; set; } = null!;

    public IncidentStatus Status { get; set; } = IncidentStatus.New;

    public int OccurrencesCount { get; set; } = 1;

    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;

    public bool IsResolved { get; set; }

    public DateTime? ResolvedAt { get; set; }

    // מתי נפתחה לאחרונה: זמן היצירה, או הזמן שבו חזרה אחרי שסומנה כפתורה.
    // לפיו ממוינת הרשימה ונספר תג ה"חדשות", כדי שתקלה ישנה שחזרה תיראה
    public DateTime LastOpenedAt { get; set; } = DateTime.UtcNow;

    // הזינוק האחרון שעליו נשלחה התראה (ראו IncidentSpike)
    public DateTime? LastSpikeAt { get; set; }

    // מזהה המעקב של ההופעה האחרונה שהגיעה עם מזהה
    [MaxLength(32)]
    public string? LastTraceId { get; set; }

    // מה בפועל פתר את זה - לא נאכף כחובה (סגירה מהירה בלי הסבר עדיין אפשרית),
    // אבל בלי זה כל "איך תוקן בפעם הקודמת" הולך לאיבוד ברגע שתקרית נסגרת.
    // תקרית עתידית עם אותו Fingerprint לא קיימת (ממילא הייתה מתמזגת לשורה
    // הזו דרך ApplyToExistingIncidentAsync) - זה שימושי בעיקר לתקרית דומה
    // אך לא זהה, שמפתח/סוכן AI יכול לקרוא ידנית כהקשר היסטורי
    public string? ResolutionNotes { get; set; }

    // Navigation Properties
    // הערה: אין ניווט EF-מנוהל ל-ErrorCatalog בכוונה - הקישור נעשה בשכבת השירות
    // כ"חיפוש רך" לפי ErrorCode (ראו IncidentService), כי אילוץ FK אמיתי ידחה
    // תקרית עם קוד שגיאה שעוד לא תועד בקטלוג
    public virtual IncidentDetailPayload? Details { get; set; }

    // כל המשתמשים שנתקלו בתקרית הזו לאורך זמן (רבים-לרבים) - לא רק האחרון
    public virtual ICollection<IncidentReporter> Reporters { get; set; } = [];
}