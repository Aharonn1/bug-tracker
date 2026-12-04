using System.ComponentModel.DataAnnotations;
using MyBackendApi.Models.Common;

namespace MyBackendApi.Models.Entities;

public class User : AuditableEntity
{
    [Key]
    public int Id { get; set; }

    [Required]
    [MaxLength(120)]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string PasswordHash { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.User;

    public bool IsActive { get; set; } = true;

    // דגל-ייעוד לחשבונות-תצוגה (כמו "חוברת מהנדס AI") שצריכים לראות אך-ורק
    // את עמוד-ה-AI גם אם יש להם הרשאת SiteAdmin (כי זו ההרשאה היחידה שחושפת
    // את הטאב בכלל) - בלי זה, חשבון כזה היה רואה את כל שאר הטאבים-למנהלים
    // (תקריות, אבטחה, משרדים וכו') שלא רלוונטיים למטרתו. ברירת-מחדל false
    // לכל חשבון רגיל; אין דרך להפעיל את זה דרך הממשק - עדכון ישיר ב-DB בלבד
    public bool RestrictedToAiBooklet { get; set; }

    // הגנת account lockout - עצמאית לגמרי מה-rate limiter הגלובלי (שהוא לפי
    // IP). תוקף נחוש יכול לעקוף הגבלה לפי-IP בקלות (הרבה כתובות/פרוקסי), אבל
    // לא יכול לעקוף הגבלה שעוקבת אחרי *החשבון* עצמו, לא מאיפה הבקשה הגיעה
    public int FailedLoginAttempts { get; set; }
    public DateTime? LockedOutUntil { get; set; }

    // null = מעולם לא ביקר במסך התקריות - "חדשות" מחושב מול DateTime.UtcNow
    // של רגע הבקשה במקרה הזה, לא מול null/MinValue (ראו IncidentsController)
    public DateTime? IncidentsLastViewedAt { get; set; }
}
