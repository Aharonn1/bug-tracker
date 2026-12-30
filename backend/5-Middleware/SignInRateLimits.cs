using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace MyBackendApi.Middleware;

// לכניסה לאתר מסלול משלה. כש-100 אנשים נכנסים באותו רגע, רובם רק מחכים לתור של בדיקת
// הסיסמה (ראו AuthService). במסלול הכללי הם תפסו את כל המקומות: חלקם נדחו, וגם מי שכבר
// עובד באתר. המגבלה של 10 ניסיונות בדקה לכתובת (מדיניות "auth") חלה עליהם כרגיל
public static class SignInRateLimits
{
    public const string PolicyName = "auth";
    public const int InParallel = 20;
    public const int Waiting = 300;

    // null - הבקשה אינה כניסה
    public static RateLimitPartition<string>? ConcurrencyPartition(HttpContext ctx) =>
        ctx.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == PolicyName
            ? RateLimitPartition.GetConcurrencyLimiter("sign-in", _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = InParallel,
                QueueLimit = Waiting,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            })
            : null;
}
