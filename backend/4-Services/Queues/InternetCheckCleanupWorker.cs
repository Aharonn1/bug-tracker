using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Services.Core;

namespace MyBackendApi.Services.Queues;

public class InternetCheckCleanupWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<InternetCheckCleanupWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var oldest = DateTime.UtcNow.AddDays(-InternetCheckService.RetentionDays);
                await context.InternetChecks.Where(c => c.CheckedAt < oldest).ExecuteDeleteAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "מחיקת בדיקות אינטרנט ישנות נכשלה, ניסיון נוסף מחר");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }
}
