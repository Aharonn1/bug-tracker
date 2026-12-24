using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Interfaces;

namespace MyBackendApi.Services.Queues;

// סוריקה תקופתית של FailedIncidentIngestions (Dead-Letter) - מנסה לפרוק
// מחדש תקריות שנכשלו בעיבוד הראשוני, עד תקרת MaxAttempts. אותה תבנית
// PeriodicTimer כמו DbOutageFlushWorker, אבל ה-bookkeeping עצמו חי ב-
// FailedIncidentService (משותף עם ה-endpoint הידני "נסה שוב")
public class FailedIncidentRetryWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<FailedIncidentRetryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CheckInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RetryPendingAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // חריגה שיוצאת מ-BackgroundService סוגרת את כל השרת (StopHost) -
                // נפילה זמנית של המסד לא צריכה לעשות את זה
                logger.LogError(ex, "סוויפ Dead-Letter נכשל - ניסיון נוסף בעוד {Interval}", CheckInterval);
            }
        }
    }

    private async Task RetryPendingAsync(CancellationToken stoppingToken)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var failedIncidentService = scope.ServiceProvider.GetRequiredService<IFailedIncidentService>();

        // שורה שנגעו בה בדקה האחרונה אולי מטופלת ברגע זה בשרת אחר
        var notInProgress = DateTime.UtcNow - CheckInterval / 2;

        var pending = await context.FailedIncidentIngestions
            .Where(f => f.ResolvedAt == null && f.AttemptCount < FailedIncidentService.MaxAttempts && f.LastAttemptAt < notInProgress)
            .OrderBy(f => f.FirstFailedAt)
            .Take(100) // תקרת batch-per-tick - לא עובד ללא הגבלה אם ה-DLQ מצטבר
            .ToListAsync(stoppingToken);

        if (pending.Count == 0) return;

        var succeeded = 0;
        foreach (var entry in pending)
        {
            // כמה שרתים מגיעים לאותה רשימה באותה דקה. רק מי שהעדכון שלו תפס את
            // השורה מנסה אותה - אחרת אותו דיווח היה נספר פעמיים
            var seenAttempt = entry.LastAttemptAt;
            var claimed = await context.FailedIncidentIngestions
                .Where(f => f.Id == entry.Id && f.ResolvedAt == null && f.LastAttemptAt == seenAttempt)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.LastAttemptAt, DateTime.UtcNow), stoppingToken);
            if (claimed == 0) continue;

            if (await failedIncidentService.AttemptSingleRetryAsync(entry, stoppingToken))
            {
                succeeded++;
            }
        }

        if (succeeded > 0)
        {
            logger.LogInformation("{Count}/{Total} רשומות Dead-Letter נפרקו בהצלחה בסוויפ זה", succeeded, pending.Count);
        }
    }
}
