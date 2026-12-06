using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyBackendApi.Models.Entities;

// יומן ביקורת (Audit Log) לכל קריאת כלי MCP - פער שזוהה מראש בתכנון שלב 1
// של אינטגרציית MCP (עוזר AI חיצוני של הלקוח, כמו Claude/ChatGPT, מתחבר
// לקריאת-נתונים בלבד מול ה-API הזה). בכוונה רק מטא-דאטה (מי, איזה כלי,
// מתי, הצליח/נכשל) ולא פרמטרים/תוצאות בפועל - כדי לא ליצור עותק שני של
// מידע רגיש (תוכן תקריות) שצריך להגן עליו בנפרד. ראו McpAuditLogger.
//
// בניגוד ל-FailedIncidentIngestion/AzureAlertOccurrence (יומנים תפעוליים
// חוצי-לקוחות שה-SiteAdmin רואה חוצה את כל הלקוחות) - כאן כל משרד אמור
// לראות רק את יומן הקריאות-לכלי-AI *שלו עצמו* בעתיד (למשל "מי מהעובדים
// שלנו שאל את ה-AI על תקריות"), ולכן יש HasQueryFilter לפי TenantId
// ב-AppDbContext, בדיוק כמו SystemErrorIncident/BugReport/User - גם אם
// אף endpoint לא קורא מהטבלה הזו בשלב הזה
[Table("McpToolCallLogs")]
public class McpToolCallLog
{
    [Key]
    public long Id { get; set; }

    [Required]
    [MaxLength(64)]
    public string TenantId { get; set; } = string.Empty;

    // null כש-ICurrentUserProvider.UserId לא הצליח להיגזר מה-JWT (לא צריך
    // לקרות בפועל - MapMcp("/mcp") דורש RequireAuthorization - אבל nullable
    // מאותה סיבה בדיוק שזה nullable ב-HttpContextCurrentUserProvider עצמו)
    public int? UserId { get; set; }

    [Required]
    [MaxLength(100)]
    public string ToolName { get; set; } = string.Empty;

    public DateTime CalledAt { get; set; } = DateTime.UtcNow;

    public bool Success { get; set; }
}
