using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Models.Common;
using MyBackendApi.Services.Core;

namespace MyBackendApi.Services.Notifications;

// מאחד התראות על תקלות למייל מסכם אחד: תקלה ראשונה אחרי שקט נשלחת אחרי דקה,
// יחד עם כל מה שהצטרף אליה, ומשם לכל היותר מייל אחד לנמען בכל 10 דקות.
// ה-SiteAdmin מקבל סיכום של כל המשרדים, ומנהל משרד רק את התקלות של המשרד שלו
public class IncidentAlertWorker(
    IncidentAlertQueue queue,
    IServiceScopeFactory scopeFactory,
    IIncidentAlertSender sender,
    ILogger<IncidentAlertWorker> logger) : BackgroundService
{
    private static readonly TimeSpan CollectDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MinTimeBetweenEmails = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan RetryWindow = TimeSpan.FromHours(24);
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(10);

    // null = כל ה-SiteAdmin-ים, אחרת מנהלי המשרד הזה
    private sealed record PendingEmail(string? TenantId, List<IncidentAlert> Alerts);

    // מיילים ששליחתם נכשלה. בנפרד לכל קהל, כדי שמי שכבר קיבל לא יקבל שוב
    private List<PendingEmail> _unsent = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                if (_unsent.Count == 0)
                {
                    await queue.WaitForAlertAsync(stoppingToken);
                    await Task.Delay(CollectDelay, stoppingToken);
                }
                await FlushAsync(stoppingToken);
                // אחרי מייל, תקלות נוספות נאספות עד שיעברו 10 דקות
                await Task.Delay(MinTimeBetweenEmails - CollectDelay, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    // כיבוי מסודר (למשל דיפלוי) שולח מיד את מה שנאסף. ה-worker הזה רשום לפני
    // IncidentIngestionWorker ולכן נעצר אחריו, כשאין כבר תקלות בדרך
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(ShutdownTimeout);
        await FlushAsync(cts.Token);
    }

    // לעולם לא זורק: חריגה מ-BackgroundService הייתה סוגרת את כל השרת
    public async Task FlushAsync(CancellationToken ct)
    {
        var emails = Merge(_unsent, queue.TakeAll());
        _unsent = [];
        if (emails.Count == 0) return;

        foreach (var email in emails)
        {
            try
            {
                await SendAsync(email, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "כשל בשליחת מייל על {Count} תקלות - ניסיון נוסף במייל הבא", email.Alerts.Count);
                _unsent.Add(email);
            }
        }
    }

    private static List<PendingEmail> Merge(List<PendingEmail> unsent, List<IncidentAlert> alerts)
    {
        var cutoff = DateTime.UtcNow - RetryWindow;
        var siteAdmins = unsent.Where(e => e.TenantId is null).SelectMany(e => e.Alerts)
            .Where(a => a.OccurredAt > cutoff).Concat(alerts).ToList();
        var offices = unsent.Where(e => e.TenantId is not null).SelectMany(e => e.Alerts)
            .Where(a => a.OccurredAt > cutoff).Concat(alerts)
            .GroupBy(a => a.TenantId)
            .Select(g => new PendingEmail(g.Key, g.ToList()));

        List<PendingEmail> all = [new PendingEmail(null, siteAdmins), .. offices];
        return all.Where(e => e.Alerts.Count > 0).ToList();
    }

    private async Task SendAsync(PendingEmail email, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // IgnoreQueryFilters כי אין כאן HttpContext שממנו מגיע המשרד הנוכחי
        var recipients = await context.Users
            .IgnoreQueryFilters()
            .Where(u => u.IsActive && (email.TenantId == null
                ? u.Role == UserRole.SiteAdmin
                : u.Role == UserRole.Admin && u.TenantId == email.TenantId))
            .Select(u => new AlertRecipient(u.Email, u.FullName))
            .ToListAsync(ct);

        if (recipients.Count == 0)
        {
            logger.LogInformation("אין נמענים למייל על {Count} תקלות ({TenantId})", email.Alerts.Count, email.TenantId ?? "SiteAdmin");
            return;
        }

        var catalogs = await scope.ServiceProvider.GetRequiredService<ErrorCatalogCacheService>().GetAllAsync(ct);
        await sender.SendAsync(recipients, IncidentAlertEmail.Compose(email.Alerts, catalogs), ct);
    }
}
