using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using MyBackendApi.Services.Auth;

namespace MyBackendApi.Middleware;

// מגבלות על דיווחי תקלות. עובדים של אותו משרד יוצאים לרוב מכתובת IP אחת, ולכן
// דיווח של משתמש מחובר נספר לפי המשתמש והמשרד ולא לפי הכתובת.
//
// המשתמש והמשרד נלקחים רק מה-JWT החתום. דיווח אנונימי נשאר מוגבל לפי IP, וה-
// X-Tenant-Id שלו לא משפיע על המגבלה: אחרת אפשר היה לעקוף אותה בשם משרד
// מומצא, או לשרוף את המכסה של משרד אחר
public static class ReportRateLimits
{
    public const string PolicyName = "ingest";
    public const int PerUserPerMinute = 30;
    public const int PerOfficePerMinute = 300;
    public const int PerAnonymousIpPerMinute = 30;

    private static bool IsReport(HttpContext ctx) =>
        ctx.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == PolicyName;

    public static bool IsSignedInReport(HttpContext ctx) =>
        IsReport(ctx)
        && UserId(ctx) is not null
        && OfficeId(ctx) is not null;

    // המשתמש לפני המשרד: בקשה שנדחתה לפי המשתמש לא מגיעה למונה של המשרד, ולכן
    // דפדפן אחד שנתקע בלולאה לא חוסם את שאר העובדים
    public static PartitionedRateLimiter<HttpContext> CreateSignedInLimiter() =>
        PartitionedRateLimiter.CreateChained(
            PartitionedRateLimiter.Create<HttpContext, string>(ctx => IsSignedInReport(ctx)
                ? PerMinute($"user:{UserId(ctx)}", PerUserPerMinute)
                : RateLimitPartition.GetNoLimiter("other")),
            PartitionedRateLimiter.Create<HttpContext, string>(ctx => IsSignedInReport(ctx)
                ? PerMinute($"office:{OfficeId(ctx)}", PerOfficePerMinute)
                : RateLimitPartition.GetNoLimiter("other")));

    public static RateLimitPartition<string> AnonymousPolicy(HttpContext ctx) => IsSignedInReport(ctx)
        ? RateLimitPartition.GetNoLimiter("signed-in")
        : PerMinute(TrustedClientIp.Resolve(ctx), PerAnonymousIpPerMinute);

    // לדיווחים מסלול משלהם: שמירת דיווח היא שורה אחת במסד, אז עדיף שמאות
    // דיווחים שמגיעים באותו רגע יחכו מעט בתור מאשר שיידחו או יתפסו את התקרה
    // של המשתמשים שעובדים באתר. null - הבקשה אינה דיווח
    public static RateLimitPartition<string>? ConcurrencyPartition(HttpContext ctx) => IsReport(ctx)
        ? RateLimitPartition.GetConcurrencyLimiter("reports", _ => new ConcurrencyLimiterOptions
        {
            PermitLimit = 20,
            QueueLimit = 1000,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        })
        : null;

    private static string? UserId(HttpContext ctx) => ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

    private static string? OfficeId(HttpContext ctx) => ctx.User.FindFirst("tenantId")?.Value;

    private static RateLimitPartition<string> PerMinute(string key, int permits) =>
        RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 2,
            QueueLimit = 0,
        });
}
