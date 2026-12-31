namespace MyBackendApi.Models.Entities;

public enum InternetProblem : byte
{
    None = 0,
    // איטי או מנותק גם מול Google
    Client = 1,
    // Google עונה מהר ורק השרת שלנו איטי
    Server = 2,
}

// תוצאה של בדיקת אינטרנט אחת. בכוונה בלי כתובת ה-IP: נשמר רק שם הספק. שורה נמחקת
// אחרי 30 יום (InternetCheckCleanupWorker). בלי HasQueryFilter, כי הזיהוי של תקלה
// אצל ספק משווה בין משרדים. כל שאילתה ב-InternetCheckService מסננת לפי משרד בעצמה
public class InternetCheck
{
    public long Id { get; set; }
    public string TenantId { get; set; } = string.Empty;
    public int UserId { get; set; }
    public string? Provider { get; set; }
    public DateTime CheckedAt { get; set; } = DateTime.UtcNow;

    // null = לא התקבלה תשובה
    public double? LatencyMs { get; set; }
    public int PingAttempts { get; set; }
    public int PingFailures { get; set; }
    public InternetProblem Problem { get; set; }

    // מכאן: רק בדוח מלא. Verdict הוא הכותרת שהמשתמש רואה, והוא מה שמבדיל דוח מלא
    // מהבדיקה הקצרה שרצה בכל כניסה לאתר
    public string? Verdict { get; set; }
    public bool Automatic { get; set; }
    public double? ExternalLatencyMs { get; set; }
    public string? GatewayStatus { get; set; }
    public double? DownloadMbps { get; set; }
    public double? UploadMbps { get; set; }
}
