using MyBackendApi.Services.Agent;

namespace MyBackendApi.Services.Queues;

// בדיקה יומית אם התפרסם שבוע-עדכון חדש ב-Claude Code (code.claude.com) -
// אותה תבנית PeriodicTimer כמו FailedIncidentRetryWorker/DbOutageFlushWorker,
// עם שני הבדלים מכוונים: (1) בדיקה אחת מיידית עם עליית התהליך, כי בניגוד
// ל-dead-letter-retry, כאן "לחכות 24 שעות לבדיקה הראשונה אחרי דיפלוי" פוגע
// בפועל בשימושיות; (2) כל הטיק עטוף ב-try/catch מלא - זו קריאת-רשת לאתר
// חיצוני (לא רק DB מקומי), וכשל-רשת זמני או שינוי-פורמט באתר לעולם לא
// אמורים להפיל את ה-Worker כולו
public class ClaudeCodeUpdateCheckWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ClaudeCodeUpdateCheckWorker> logger) : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunCheckSafelyAsync(stoppingToken);

        using var timer = new PeriodicTimer(CheckInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunCheckSafelyAsync(stoppingToken);
        }
    }

    private async Task RunCheckSafelyAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var checker = scope.ServiceProvider.GetRequiredService<ClaudeCodeUpdateCheckerService>();
            await checker.CheckForUpdatesAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "בדיקת עדכוני Claude Code נכשלה - ננסה שוב בסבב הבא");
        }
    }
}
