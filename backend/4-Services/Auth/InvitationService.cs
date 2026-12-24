using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Auth;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Interfaces;

namespace MyBackendApi.Services.Auth;

public class InvitationService(AppDbContext context, IInvitationEmailSender emailSender) : IInvitationService
{
    private static readonly TimeSpan Validity = TimeSpan.FromDays(7);
    private static readonly PasswordHasher<User> Hasher = new();

    // סיומות שכל אחד יכול לפתוח בהן תיבה, ולכן הן לא מעידות על משרד
    private static readonly HashSet<string> SharedEmailDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmail.com", "googlemail.com", "outlook.com", "outlook.co.il", "hotmail.com", "hotmail.co.il", "live.com",
        "msn.com", "yahoo.com", "yahoo.co.il", "ymail.com", "icloud.com", "me.com", "mac.com", "aol.com",
        "proton.me", "protonmail.com", "gmx.com", "mail.com", "zoho.com",
        "walla.co.il", "walla.com", "nana10.co.il", "netvision.net.il", "bezeqint.net", "zahav.net.il",
        "013.net", "013net.net", "012.net.il", "014.net.il", "017.net.il", "inter.net.il", "barak.net.il",
    };

    public async Task<InvitationResponseDto> InviteAsync(int invitedByUserId, string email, CancellationToken ct = default)
    {
        var tenantId = context.CurrentTenantId;
        email = email.Trim();

        await EnsureEmailCanJoinAsync(email, tenantId, ct);

        var inviterName = await context.Users.IgnoreQueryFilters()
            .Where(u => u.Id == invitedByUserId).Select(u => u.FullName).SingleAsync(ct);

        var invitation = await context.Invitations
            .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.Email == email && i.AcceptedAt == null, ct);
        if (invitation is null)
        {
            invitation = new Invitation { TenantId = tenantId, Email = email };
            context.Invitations.Add(invitation);
        }

        var rawToken = OneTimeToken.Generate();
        invitation.TokenHash = OneTimeToken.Hash(rawToken);
        invitation.InvitedByUserId = invitedByUserId;
        invitation.CreatedAt = DateTime.UtcNow;
        invitation.ExpiresAt = invitation.CreatedAt.Add(Validity);
        await context.SaveChangesAsync(ct);

        if (!await emailSender.SendAsync(email, inviterName, rawToken, invitation.ExpiresAt, ct))
        {
            // הזמנה שאף אחד לא קיבל לא צריכה להופיע אצל המנהל/ת כאילו נשלחה
            context.Invitations.Remove(invitation);
            await context.SaveChangesAsync(CancellationToken.None);
            throw new InvitationEmailNotSentException();
        }

        return ToDto(invitation);
    }

    // סינון מפורש לפי משרד: ה-Global Query Filter נותן ל-SiteAdmin לראות הכל
    public async Task<IReadOnlyList<InvitationResponseDto>> GetPendingAsync(CancellationToken ct = default)
    {
        var tenantId = context.CurrentTenantId;
        var now = DateTime.UtcNow;
        var pending = await context.Invitations.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.AcceptedAt == null && i.ExpiresAt > now)
            .OrderByDescending(i => i.CreatedAt)
            .Take(200)
            .ToListAsync(ct);
        return pending.Select(ToDto).ToList();
    }

    public async Task CancelAsync(long id, CancellationToken ct = default)
    {
        var tenantId = context.CurrentTenantId;
        var invitation = await context.Invitations
            .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId && i.AcceptedAt == null, ct);
        if (invitation is null) return;

        context.Invitations.Remove(invitation);
        await context.SaveChangesAsync(ct);
    }

    // IgnoreQueryFilters: מי שמקבל הזמנה עוד לא מחובר, והטוקן הוא שקובע את המשרד
    public async Task AcceptAsync(AcceptInvitationRequestDto dto, CancellationToken ct = default)
    {
        var tokenHash = OneTimeToken.Hash(dto.Token);
        var invitation = await context.Invitations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(i => i.TokenHash == tokenHash, ct);

        if (invitation is null || invitation.AcceptedAt is not null || invitation.ExpiresAt < DateTime.UtcNow)
        {
            throw new InvalidOrExpiredInvitationException();
        }

        // ייתכן שמשרד אחר הזמין את אותו אימייל והוא כבר הצטרף אליו
        if (await context.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == invitation.Email, ct))
        {
            throw new EmailAlreadyExistsException(invitation.Email);
        }

        var user = new User
        {
            FullName = dto.FullName.Trim(),
            Email = invitation.Email,
            Role = UserRole.User,
            TenantId = invitation.TenantId,
        };
        user.PasswordHash = Hasher.HashPassword(user, dto.Password);
        context.Users.Add(user);
        invitation.AcceptedAt = DateTime.UtcNow;

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // לחיצה כפולה על אותה הזמנה - האינדקס הייחודי על (משרד, אימייל) תפס אותה
            throw new EmailAlreadyExistsException(invitation.Email);
        }
    }

    private async Task EnsureEmailCanJoinAsync(string email, string tenantId, CancellationToken ct)
    {
        var existingTenants = await context.Users.IgnoreQueryFilters()
            .Where(u => u.Email == email).Select(u => u.TenantId).ToListAsync(ct);
        if (existingTenants.Contains(tenantId))
        {
            throw new InvitationNotAllowedException("הכתובת הזו כבר רשומה במשרד שלך");
        }

        // אותה הודעה לשני המקרים, כדי לא לספר למשרד אחד מי הלקוחות של משרד אחר
        if (existingTenants.Count > 0 || await DomainBelongsToAnotherOfficeAsync(email, tenantId, ct))
        {
            throw new InvitationNotAllowedException("אי אפשר להזמין את הכתובת הזו למשרד שלך");
        }
    }

    // סיומת של משרד (cohen-law.co.il) שייכת למשרד שכבר יש לו משתמשים בה. אם גם
    // לנו יש משתמשים באותה סיומת, היא משותפת לשנינו ומותרת
    private async Task<bool> DomainBelongsToAnotherOfficeAsync(string email, string tenantId, CancellationToken ct)
    {
        var domain = email[(email.LastIndexOf('@') + 1)..];
        if (SharedEmailDomains.Contains(domain)) return false;

        var suffix = "@" + domain;
        var owners = await context.Users.IgnoreQueryFilters()
            .Where(u => u.Email.EndsWith(suffix))
            .Select(u => u.TenantId)
            .Distinct()
            .ToListAsync(ct);
        return owners.Count > 0 && !owners.Contains(tenantId);
    }

    private static InvitationResponseDto ToDto(Invitation i) => new(i.Id, i.Email, i.CreatedAt, i.ExpiresAt);
}
