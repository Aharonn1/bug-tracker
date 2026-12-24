namespace MyBackendApi.Models.Entities;

// הזמנה של מנהל/ת משרד לעובד. המשרד נקבע כאן, על ידי מי ששלח, ולא על ידי מי
// שמקבל - כך שאף אחד לא יכול לצרף את עצמו למשרד. נשמר רק ה-hash של הטוקן,
// מאותה סיבה כמו ב-PasswordResetToken
public class Invitation
{
    public long Id { get; set; }

    public string TenantId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;

    public int InvitedByUserId { get; set; }
    public User InvitedByUser { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
}
