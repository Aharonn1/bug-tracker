namespace MyBackendApi.Models.Entities;

// דיווח שהתקבל (202) ועדיין לא עובד - שורה בתור הקבוע (ראו IncidentQueue).
// נמחקת באותו SaveChanges ששומר את התקרית, כך שדיווח לא נעלם ולא נספר פעמיים.
// כמו FailedIncidentIngestion: רשומת תפעול חוצת-לקוחות, בלי HasQueryFilter
public class PendingIncidentReport
{
    public long Id { get; set; }
    public string DtoJson { get; set; } = string.Empty;
    public DateTime EnqueuedAt { get; set; } = DateTime.UtcNow;

    // שרת שלקח את השורה "מחזיק" בה עד הזמן הזה. אם הוא נפל באמצע, התוקף
    // פג ושרת אחר (או אותו שרת אחרי הפעלה מחדש) לוקח אותה
    public DateTime? LockedUntil { get; set; }
}
