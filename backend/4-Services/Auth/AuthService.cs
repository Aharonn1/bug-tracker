using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MyBackendApi.Data;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Auth;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Diagnostics;
using MyBackendApi.Services.Interfaces;
using SendGrid;
using SendGrid.Helpers.Mail;
using static MyBackendApi.Services.Diagnostics.DatabaseExceptionDetector;

namespace MyBackendApi.Services.Auth;

public class AuthService(
    AppDbContext context,
    IConfiguration configuration,
    DbOutageLog dbOutageLog,
    IHttpContextAccessor httpContextAccessor,
    ILogger<AuthService> logger) : IAuthService
{
    // PasswordHasher הוא stateless ובטוח לשימוש חוזר - חלק מ-Microsoft.AspNetCore.Identity
    // (מגיע דרך ה-Shared Framework של Microsoft.NET.Sdk.Web, בלי צורך בחבילה נפרדת)
    private static readonly PasswordHasher<User> Hasher = new();

    private const string DefaultTenantId = "default-tenant";

    // Hash קבוע, לא סוד ולא משויך לאף משתמש אמיתי - נוצר פעם אחת בעליית
    // התהליך, משמש רק כ"עבודה מדומה" לאיזון תזמון בנתיב "אימייל לא קיים"
    // (ראו LoginAsync) כדי לא לחשוף קיום/אי-קיום חשבון דרך זמן תגובה
    private static readonly string DummyPasswordHash = Hasher.HashPassword(new User(), "dummy-password-for-timing-equalization-only");

    // בדיקת סיסמה איטית בכוונה ותופסת ליבה שלמה. כשרבים נכנסים יחד בודקים לפי התור, אחת
    // לכל ליבה: אחרת כולן מתחלקות באותו מעבד, כולם מסיימים רק בסוף, ומי שכבר עובד באתר נתקע
    private static readonly SemaphoreSlim PasswordCheckTurn = new(Environment.ProcessorCount);

    private static async Task<T> InPasswordTurnAsync<T>(Func<T> check, CancellationToken ct)
    {
        await PasswordCheckTurn.WaitAsync(ct);
        try { return check(); }
        finally { PasswordCheckTurn.Release(); }
    }

    // ברירות מחדל: 5 ניסיונות כושלים נועלים את החשבון ל-15 דקות. זו הגנה
    // עצמאית לגמרי מה-rate limiter הגלובלי (שפועל לפי IP, ראו Program.cs) -
    // תוקף עם הרבה כתובות IP/פרוקסי יכול לעקוף הגבלה לפי-IP בקלות יחסית,
    // אבל לא יכול לעקוף הגבלה שעוקבת אחרי *החשבון* עצמו
    private int MaxFailedLoginAttempts => configuration.GetValue<int?>("Auth:MaxFailedLoginAttempts") ?? 5;
    private TimeSpan LockoutDuration => TimeSpan.FromMinutes(configuration.GetValue<int?>("Auth:LockoutDurationMinutes") ?? 15);

    // חסימת IP - שכבה שלישית, עצמאית גם מה-rate limiter (שמתאפס כל דקה) וגם
    // מנעילת החשבון הבודד (שלא "רואה" שאותו IP בדיוק מנסה על כמה חשבונות
    // שונים). מופעלת רק כש-IP אחד גורם לנעילת כמה חשבונות *שונים* תוך חלון
    // זמן - חתימה קלאסית של credential-stuffing, לא טעות הקלדה של משתמש בודד
    private int IpBanDistinctAccountsThreshold => configuration.GetValue<int?>("Auth:IpBanDistinctAccountsThreshold") ?? 3;
    private int IpBanWindowHours => configuration.GetValue<int?>("Auth:IpBanWindowHours") ?? 24;
    private int IpBanDurationHours => configuration.GetValue<int?>("Auth:IpBanDurationHours") ?? 24;

    // חלון קצר בכוונה - קישור איפוס סיסמה שמונח בתיבת מייל זמן רב הוא חשיפה
    // מיותרת, ובקשת קישור חדש היא פעולה זולה וזמינה למשתמש בכל רגע
    private TimeSpan ResetTokenValidity => TimeSpan.FromMinutes(configuration.GetValue<int?>("Auth:PasswordResetTokenMinutes") ?? 30);

    // X-Client-IP, לא RemoteIpAddress/X-Forwarded-For הניתנים לזיוף - ראו
    // TrustedClientIp.cs להסבר המלא
    private string ClientIp => httpContextAccessor.HttpContext is { } ctx ? TrustedClientIp.Resolve(ctx) : "unknown";

    private string? CurrentTenantIdOrNull()
    {
        try { return context.CurrentTenantId; }
        catch { return null; }
    }

    private async Task LogAttemptAsync(string email, LoginAttemptOutcome outcome, string? tenantId, CancellationToken ct)
    {
        context.LoginAttempts.Add(new LoginAttempt
        {
            Email = email,
            IpAddress = ClientIp,
            TenantId = tenantId,
            Outcome = outcome
        });
        await context.SaveChangesAsync(ct);
    }

    private async Task EnsureIpNotBlockedAsync(CancellationToken ct)
    {
        // AsNoTracking - נקרא בכל ניסיון התחברות בודד בלי יוצא מן הכלל, אף
        // פעם לא כותב את ה-entity הזה חזרה (רק קורא BlockedUntil), אז אין
        // סיבה שה-change tracker של EF יעקוב אחריו
        var ip = ClientIp;
        var block = await context.BlockedIpAddresses.AsNoTracking().FirstOrDefaultAsync(b => b.IpAddress == ip, ct);
        if (block is not null && block.BlockedUntil > DateTime.UtcNow)
        {
            await LogAttemptAsync("", LoginAttemptOutcome.IpBlocked, CurrentTenantIdOrNull(), ct);
            throw new IpBlockedException(block.BlockedUntil - DateTime.UtcNow);
        }
    }

    // נקראת רק כשנוצרת נעילת-חשבון *חדשה* - לא על כל ניסיון חוזר נגד חשבון
    // שכבר נעול, כדי לא לבדוק את אותו דבר שוב ושוב לחינם
    private async Task CheckAndEscalateIpBanAsync(CancellationToken ct)
    {
        var ip = ClientIp;
        var since = DateTime.UtcNow.AddHours(-IpBanWindowHours);

        var distinctLockedAccounts = await context.LoginAttempts
            .Where(a => a.IpAddress == ip && a.Outcome == LoginAttemptOutcome.AccountLocked && a.AttemptedAt > since)
            .Select(a => a.Email)
            .Distinct()
            .CountAsync(ct);

        if (distinctLockedAccounts < IpBanDistinctAccountsThreshold) return;

        var existing = await context.BlockedIpAddresses.FirstOrDefaultAsync(b => b.IpAddress == ip, ct);
        var blockedUntil = DateTime.UtcNow.AddHours(IpBanDurationHours);
        var reason = $"נעל {distinctLockedAccounts} חשבונות שונים תוך {IpBanWindowHours} שעות";

        if (existing is null)
        {
            context.BlockedIpAddresses.Add(new BlockedIpAddress
            {
                IpAddress = ip,
                BlockedUntil = blockedUntil,
                Reason = reason
            });
        }
        else
        {
            existing.BlockedUntil = blockedUntil;
            existing.Reason = reason;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await context.SaveChangesAsync(ct);
    }

    // המשרד נקבע לפי האימייל: לפני התחברות אף אחד לא יודע עדיין לאיזה משרד
    // המשתמש שייך, ולכן IgnoreQueryFilters. הייחודיות ב-DB היא per-tenant, אז
    // ייתכן שאותו אימייל כבר רשום ביותר ממשרד אחד
    private Task<List<User>> FindActiveAccountsAsync(string email, CancellationToken ct) =>
        context.Users
            .IgnoreQueryFilters()
            .Where(u => u.Email == email && u.IsActive)
            .OrderBy(u => u.Id)
            .ToListAsync(ct);

    // כמעט תמיד יש התאמה אחת. כשאותו אימייל ואותה סיסמה קיימים בכמה משרדים,
    // מעדיפים את המשרד האחרון מהדפדפן הזה (ה-header), ואז את המשרד הראשי שאליו
    // התחברו עד היום. מעבר לזה לא מנחשים. בטוח לסמוך כאן על ה-header: הוא רק
    // בוחר בין חשבונות שהסיסמה כבר אומתה מולם
    private User SelectAccount(List<User> matches)
    {
        if (matches.Count == 1) return matches[0];

        var lastTenantId = CurrentTenantIdOrNull();
        return matches.FirstOrDefault(u => u.TenantId == lastTenantId)
            ?? matches.FirstOrDefault(u => u.TenantId == DefaultTenantId)
            ?? throw new AmbiguousTenantException();
    }

    private async Task RegisterFailedLoginAsync(string email, List<User> accounts, CancellationToken ct)
    {
        var newlyLocked = new List<User>();
        foreach (var account in accounts)
        {
            account.FailedLoginAttempts++;
            if (account.FailedLoginAttempts < MaxFailedLoginAttempts) continue;

            account.LockedOutUntil = DateTime.UtcNow.Add(LockoutDuration);
            account.FailedLoginAttempts = 0;
            newlyLocked.Add(account);
        }
        await context.SaveChangesAsync(ct);

        if (newlyLocked.Count == 0)
        {
            await LogAttemptAsync(email, LoginAttemptOutcome.InvalidCredentials, accounts[0].TenantId, ct);
            return;
        }

        await LogAttemptAsync(email, LoginAttemptOutcome.AccountLocked, newlyLocked[0].TenantId, ct);
        await CheckAndEscalateIpBanAsync(ct);

        if (newlyLocked.Count == accounts.Count) throw new AccountLockedException(LockoutDuration);
    }

    public async Task<AuthResponseDto> LoginAsync(LoginRequestDto dto, CancellationToken ct = default)
    {
        // נבדק *לפני* כל גישה לטבלת המשתמשים - IP חסום לא אמור לגרום לשום
        // שאילתה נוספת, אותו עיקרון בדיוק כמו "אותה שגיאה למשתמש לא קיים"
        await EnsureIpNotBlockedAsync(ct);

        List<User> accounts;
        try
        {
            accounts = await FindActiveAccountsAsync(dto.Email, ct);
        }
        catch (Exception ex) when (IsDatabaseConnectivityException(ex))
        {
            // כאן, ולא ב-GlobalExceptionHandler הגנרי, כי יש לנו את האימייל
            // שהוקלד - אחרת "אצל מי" הייתה נשארת "לא מזוהה" תמיד בכשל כזה
            RecordDbOutage(ex, "ניסיון התחברות", dto.Email);
            throw;
        }

        if (accounts.Count == 0)
        {
            // "עבודה מדומה" - מריצים PBKDF2 מול hash קבוע גם כשהמשתמש לא קיים
            // בכלל, כדי שזמן התגובה לא יבגוד את מה שההודעה עצמה מכוונת להסתיר.
            // בלי זה, "אימייל לא קיים" חוזר כמעט מיידית בעוד "סיסמה שגויה"
            // (למטה) כולל PBKDF2 יקר בכוונה - פער תזמון מדיד שחושף קיום/אי-קיום
            // חשבון, גם כששתי התשובות זהות לגמרי בתוכן ובקוד הסטטוס
            await InPasswordTurnAsync(() => Hasher.VerifyHashedPassword(new User(), DummyPasswordHash, dto.Password), ct);
            await LogAttemptAsync(dto.Email, LoginAttemptOutcome.UnknownEmail, CurrentTenantIdOrNull(), ct);
            throw new InvalidCredentialsException();
        }

        // בדיקת נעילה *לפני* אימות הסיסמה - אין טעם לבדוק סיסמה על חשבון
        // שכבר נעול, וזה גם מונע "ניחוש" נוסף על חשבון נעול
        var now = DateTime.UtcNow;
        var unlocked = accounts.Where(u => u.LockedOutUntil is null || u.LockedOutUntil <= now).ToList();
        if (unlocked.Count == 0)
        {
            await LogAttemptAsync(dto.Email, LoginAttemptOutcome.AccountLocked, accounts[0].TenantId, ct);
            throw new AccountLockedException(accounts.Min(u => u.LockedOutUntil!.Value) - now);
        }

        var matches = await InPasswordTurnAsync(() => unlocked
            .Where(u => Hasher.VerifyHashedPassword(u, u.PasswordHash, dto.Password) != PasswordVerificationResult.Failed)
            .ToList(), ct);

        // אותה שגיאה בדיוק בין "משתמש לא קיים" ל"סיסמה שגויה" בכוונה - כדי לא
        // לחשוף לתוקף פוטנציאלי אילו כתובות אימייל בכלל רשומות במערכת
        if (matches.Count == 0)
        {
            await RegisterFailedLoginAsync(dto.Email, unlocked, ct);
            throw new InvalidCredentialsException();
        }

        var user = SelectAccount(matches);

        // התחברות מוצלחת - מאפסים כל מונה כשלים/נעילה קודמים מה-IP/זמן הזה
        if (user.FailedLoginAttempts != 0 || user.LockedOutUntil is not null)
        {
            user.FailedLoginAttempts = 0;
            user.LockedOutUntil = null;
            await context.SaveChangesAsync(ct);
        }

        await LogAttemptAsync(dto.Email, LoginAttemptOutcome.Success, user.TenantId, ct);
        return BuildAuthResponse(user);
    }

    public async Task<AuthResponseDto> RegisterAsync(RegisterRequestDto dto, CancellationToken ct = default)
    {
        await EnsureIpNotBlockedAsync(ct);

        try
        {
            // IgnoreQueryFilters בכוונה - ההתחברות מזהה את המשרד לפי האימייל, אז
            // אימייל חדש חייב להיות ייחודי בכל המשרדים ולא רק בנוכחי
            var emailTaken = await context.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == dto.Email, ct);
            if (emailTaken) throw new EmailAlreadyExistsException(dto.Email);

            var user = new User
            {
                FullName = dto.FullName,
                Email = dto.Email,
                Role = UserRole.User,
                TenantId = context.CurrentTenantId
            };
            user.PasswordHash = Hasher.HashPassword(user, dto.Password);

            context.Users.Add(user);

            try
            {
                await context.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // חלון מירוץ נדיר: שתי הרשמות בו-זמנית עם אותו אימייל באותו
                // לקוח, שתיהן עברו את הבדיקה למעלה לפני שהראשונה נשמרה.
                // האינדקס הייחודי ב-DB תופס את זה - מתורגם להודעה ברורה
                // במקום 500 גנרי
                throw new EmailAlreadyExistsException(dto.Email);
            }

            return BuildAuthResponse(user);
        }
        catch (Exception ex) when (IsDatabaseConnectivityException(ex))
        {
            RecordDbOutage(ex, "ניסיון הרשמה", dto.Email);
            throw;
        }
    }

    private void RecordDbOutage(Exception ex, string action, string email)
    {
        // CurrentTenantId נגזר מה-header/JWT בלבד (לא דורש DB) - בטוח לקרוא לו
        // גם כאן, כש-ה-DB עצמו נפל. בלי tenant לשייך אליו, DbOutageFlushWorker
        // לא יוכל לפרוק את הרשומה הזו נכון מאוחר יותר - אם אין header בכלל
        // (קריאה אנונימית לגמרי בלי X-Tenant-Id), פשוט מדלגים על התיעוד
        string tenantId;
        try
        {
            tenantId = context.CurrentTenantId;
        }
        catch
        {
            return;
        }

        dbOutageLog.Record(new DbOutageEntry(
            OccurredAt: DateTime.UtcNow,
            ExceptionType: ex.GetType().Name,
            Message: ex.Message,
            RequestPath: action,
            TenantId: tenantId,
            AttemptedEmail: email
        ));
    }

    // תמיד אותה תגובה (הצלחה) בין אם האימייל קיים ובין אם לא - אותו עיקרון
    // בדיוק כמו LoginAsync: לא לחשוף לתוקף פוטנציאלי אילו כתובות רשומות
    // במערכת. בקשת "שכחתי סיסמה" חוזרת ונשנית לאותו אימייל פשוט יוצרת כמה
    // טוקנים תקפים במקביל - לא בעיה, כל אחד תקף לעצמו עד שמשתמשים בו/פג תוקפו
    public async Task ForgotPasswordAsync(ForgotPasswordRequestDto dto, CancellationToken ct = default)
    {
        // אימייל שרשום בכמה משרדים מקבל קישור לכל חשבון
        foreach (var user in await FindActiveAccountsAsync(dto.Email, ct))
        {
            await CreateAndSendResetTokenAsync(user, ct);
        }
    }

    private async Task CreateAndSendResetTokenAsync(User user, CancellationToken ct)
    {
        var rawToken = GenerateRawToken();
        context.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = HashToken(rawToken),
            ExpiresAt = DateTime.UtcNow.Add(ResetTokenValidity)
        });
        await context.SaveChangesAsync(ct);

        await SendResetEmailAsync(user, rawToken, ct);
    }

    // גלובלי בכוונה - לא מסונן לפי tenant. הטוקן עצמו (אקראי, 256 ביט) הוא
    // המזהה היחיד שיש כאן; הלינק באימייל לא נושא איתו X-Tenant-Id, ואין שום
    // סיבה אבטחתית לדרוש אותו - מי שמחזיק טוקן תקף הוכיח כבר גישה לתיבת
    // המייל של המשתמש הספציפי הזה
    public async Task ResetPasswordAsync(ResetPasswordRequestDto dto, CancellationToken ct = default)
    {
        var tokenHash = HashToken(dto.Token);

        var resetToken = await context.PasswordResetTokens
            .IgnoreQueryFilters()
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

        if (resetToken is null || resetToken.UsedAt is not null || resetToken.ExpiresAt < DateTime.UtcNow)
        {
            throw new InvalidOrExpiredResetTokenException();
        }

        // איפוס מוצלח "מוכיח" בעלות על החשבון - מנקים גם נעילת brute-force
        // קיימת, בדיוק כמו שהתחברות מוצלחת רגילה מאפסת אותה
        resetToken.User.PasswordHash = Hasher.HashPassword(resetToken.User, dto.NewPassword);
        resetToken.User.FailedLoginAttempts = 0;
        resetToken.User.LockedOutUntil = null;
        resetToken.UsedAt = DateTime.UtcNow;

        await context.SaveChangesAsync(ct);
    }

    private static string GenerateRawToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    private static string HashToken(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    // אותו דפוס בדיוק כמו IncidentNotificationService (SendGrid כבר מוגדר
    // ועובד במערכת עבור התראות תקריות) - כשל שליחה לא אמור להפיל את הבקשה
    // או לחשוף למשתמש אם המייל נשלח בפועל (אותו עיקרון אנטי-enumeration)
    private async Task SendResetEmailAsync(User user, string rawToken, CancellationToken ct)
    {
        var apiKey = configuration["SendGrid:ApiKey"];
        var fromEmail = configuration["SendGrid:FromEmail"];
        var frontendBaseUrl = configuration["Frontend:BaseUrl"];

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(fromEmail) || string.IsNullOrWhiteSpace(frontendBaseUrl))
        {
            logger.LogWarning("SendGrid:ApiKey/FromEmail או Frontend:BaseUrl לא מוגדרים - מדלג על שליחת מייל איפוס סיסמה למשתמש {UserId}", user.Id);
            return;
        }

        var resetLink = $"{frontendBaseUrl.TrimEnd('/')}/?resetToken={Uri.EscapeDataString(rawToken)}";
        const string subject = "איפוס סיסמה - BugReports";
        var body =
            $"""
            שלום {user.FullName},

            התקבלה בקשה לאיפוס הסיסמה שלך במערכת BugReports.

            לחץ על הקישור הבא כדי לבחור סיסמה חדשה (בתוקף ל-{(int)ResetTokenValidity.TotalMinutes} דקות):
            {resetLink}

            אם לא ביקשת איפוס סיסמה, ניתן להתעלם מהודעה זו - הסיסמה הנוכחית שלך תישאר ללא שינוי.
            """;

        try
        {
            var client = new SendGridClient(apiKey);
            var from = new EmailAddress(fromEmail, "BugReports - אבטחת חשבון");
            var to = new EmailAddress(user.Email, user.FullName);
            var msg = MailHelper.CreateSingleEmail(from, to, subject, body, null);

            var response = await client.SendEmailAsync(msg, ct);
            if ((int)response.StatusCode >= 400)
            {
                var errBody = await response.Body.ReadAsStringAsync(ct);
                logger.LogError("SendGrid החזיר שגיאה ({StatusCode}) בשליחת מייל איפוס סיסמה למשתמש {UserId}: {Body}",
                    response.StatusCode, user.Id, errBody);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "כשל בשליחת מייל איפוס סיסמה למשתמש {UserId}", user.Id);
        }
    }

    // שינוי-סיסמה עצמי של משתמש שכבר מחובר - אין צורך בבדיקת נעילה/IP כאן,
    // המשתמש כבר עבר אימות JWT תקף כדי להגיע לכאן בכלל
    public async Task ChangePasswordAsync(int userId, ChangePasswordRequestDto dto, CancellationToken ct = default)
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new InvalidOperationException("משתמש מאומת לא נמצא");

        if (Hasher.VerifyHashedPassword(user, user.PasswordHash, dto.CurrentPassword) == PasswordVerificationResult.Failed)
        {
            throw new IncorrectCurrentPasswordException();
        }

        user.PasswordHash = Hasher.HashPassword(user, dto.NewPassword);
        await context.SaveChangesAsync(ct);
    }

    private AuthResponseDto BuildAuthResponse(User user)
    {
        var secretKey = configuration["Jwt:SecretKey"]
            ?? throw new InvalidOperationException("חסר Jwt:SecretKey בהגדרות השרת");
        var issuer = configuration["Jwt:Issuer"] ?? "BugReportsApi";
        var audience = configuration["Jwt:Audience"] ?? "BugReportsClient";
        var expiryMinutes = int.TryParse(configuration["Jwt:ExpiryMinutes"], out var minutes) ? minutes : 480;
        var expiresAt = DateTime.UtcNow.AddMinutes(expiryMinutes);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.FullName),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim("tenantId", user.TenantId)
        };

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials);

        var tokenString = new JwtSecurityTokenHandler().WriteToken(token);

        return new AuthResponseDto(
            tokenString,
            expiresAt,
            new UserResponseDto(user.Id, user.FullName, user.Email, user.Role, user.RestrictedToAiBooklet, user.TenantId));
    }
}
