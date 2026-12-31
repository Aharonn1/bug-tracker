using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Models.DTOs.Responses;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Interfaces;

namespace MyBackendApi.Services.Core;

public class UserDirectoryService(AppDbContext context, InternetProviderDirectory internetProviders) : IUserDirectoryService
{
    // לא קוראים ל-IgnoreQueryFilters כאן בכוונה - ה-Global Query Filter כבר
    // עוקף את בידוד ה-TenantId בעצמו עבור SiteAdmin (ראו AppDbContext).
    // זהו נקרא רק מתוך UsersController שכבר חוסם גישה לכל מי שאינו SiteAdmin
    // Take קבוע (לא פרמטר - אין היום UI שתומך בעימוד למסך הזה) - בלי זה,
    // זו שאילתה חוצת-טננטים ללא הגבלה בכלל: אלפי לקוחות כפול כמה משתמשים
    // כל אחד הופכים את זה בקלות לעשרות אלפי שורות בתשובה אחת. 5000 נדיב
    // דיו שלא "יחתוך" תפעולית בפועל כרגע, אבל עדיין חוסם צמיחה בלתי מוגבלת
    private const int MaxUsersReturned = 5000;
    private const int SignInHistoryDays = 90;

    public async Task<IReadOnlyList<UserSummaryDto>> GetAllUsersAsync(CancellationToken ct = default)
    {
        var users = await context.Users
            .AsNoTracking()
            .OrderBy(u => u.TenantId)
            .ThenByDescending(u => u.Role)
            .ThenBy(u => u.Id)
            .Select(u => new { u.Id, u.FullName, u.Email, u.Role, u.TenantId })
            .Take(MaxUsersReturned)
            .ToListAsync(ct);

        var lastAddresses = await GetLastSignInAddressesAsync(ct);
        return users
            .Select(u => new UserSummaryDto(u.Id, u.FullName, u.Email, u.Role, u.TenantId,
                internetProviders.Find(lastAddresses.GetValueOrDefault(UserKey(u.TenantId, u.Email)))))
            .ToList();
    }

    // הכתובת כבר נשמרת ביומן ההתחברויות לצורכי אבטחה, ולכן הספק נגזר ממנה בזמן הצגה
    // ולא נשמר בנפרד. החוצה יוצא רק שם הספק, לא הכתובת
    private async Task<Dictionary<string, string>> GetLastSignInAddressesAsync(CancellationToken ct)
    {
        var since = DateTime.UtcNow.AddDays(-SignInHistoryDays);
        var lastSignInIds = context.LoginAttempts
            .Where(a => a.Outcome == LoginAttemptOutcome.Success && a.AttemptedAt > since && a.TenantId != null)
            .GroupBy(a => new { a.TenantId, a.Email })
            .Select(g => g.Max(a => a.Id));

        var signIns = await context.LoginAttempts
            .AsNoTracking()
            .Where(a => lastSignInIds.Contains(a.Id))
            .OrderBy(a => a.Id)
            .Select(a => new { a.TenantId, a.Email, a.IpAddress })
            .ToListAsync(ct);

        var addresses = new Dictionary<string, string>();
        foreach (var signIn in signIns) addresses[UserKey(signIn.TenantId!, signIn.Email)] = signIn.IpAddress;
        return addresses;
    }

    // האימייל ביומן נשמר כפי שהוקלד, ולכן ההשוואה לא תלויה באותיות גדולות
    private static string UserKey(string tenantId, string email) => $"{tenantId}|{email}".ToLowerInvariant();

    public async Task MarkIncidentsViewedAsync(int userId, CancellationToken ct = default)
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return; // הגנתי בלבד - לא אמור לקרות למשתמש מאומת
        user.IncidentsLastViewedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(ct);
    }

    public Task<DateTime?> GetIncidentsLastViewedAtAsync(int userId, CancellationToken ct = default) =>
        context.Users.Where(u => u.Id == userId).Select(u => u.IncidentsLastViewedAt).FirstOrDefaultAsync(ct);
}
