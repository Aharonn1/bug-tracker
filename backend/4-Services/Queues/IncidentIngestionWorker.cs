using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Interfaces;

namespace MyBackendApi.Services.Queues;

public class IncidentIngestionWorker(
    IncidentQueue queue,
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<IncidentIngestionWorker> logger) : BackgroundService
{
    private const int BatchSize = 20;
    private const int MaxTenantIdLength = 64;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ReleaseTimeout = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // עיבוד מקביל חושף מירוץ בבדיקת הכפילות ב-IngestIncidentAsync - שם זה
        // מטופל (נעילה בתוך התהליך + אינדקס ייחודי ב-DB), אז בטוח להפעיל כאן
        // יותר מ-worker אחד
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = configuration.GetValue<int?>("IncidentIngestion:DegreeOfParallelism") ?? 4,
            CancellationToken = stoppingToken,
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var batch = await queue.ClaimBatchAsync(BatchSize, stoppingToken);
                if (batch.Count == 0)
                {
                    await queue.WaitForWorkAsync(PollInterval, stoppingToken);
                    continue;
                }

                await ProcessBatchAsync(batch, options);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // המסד לא זמין. אסור לתת לחריגה לצאת מכאן: היא הייתה סוגרת את
                // כל השרת (StopHost). הדיווחים נשארים בטבלה, ומנסים שוב
                logger.LogError(ex, "כשל במשיכת דיווחים מהתור - ניסיון נוסף בעוד {Delay}", PollInterval);
                await Task.Delay(PollInterval, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task ProcessBatchAsync(List<PendingIncidentReport> batch, ParallelOptions options)
    {
        try
        {
            await Parallel.ForEachAsync(batch, options, async (report, ct) => await ProcessAsync(report, ct));
        }
        catch (OperationCanceledException) when (options.CancellationToken.IsCancellationRequested)
        {
            using var releaseCts = new CancellationTokenSource(ReleaseTimeout);
            try
            {
                await queue.ReleaseAsync(batch.Select(r => r.Id).ToList(), releaseCts.Token);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "דיווחים שלא עובדו בכיבוי לא שוחררו - ייאספו כשתוקף התפיסה יפוג");
            }
            throw;
        }
    }

    public async Task ProcessAsync(PendingIncidentReport report, CancellationToken ct)
    {
        CreateIncidentDto? dto = null;
        try
        {
            dto = JsonSerializer.Deserialize<CreateIncidentDto>(report.DtoJson)
                ?? throw new InvalidOperationException("DtoJson נפתר ל-null");

            using var scope = scopeFactory.CreateScope();
            var incidentService = scope.ServiceProvider.GetRequiredService<IIncidentService>();
            await incidentService.IngestIncidentAsync(dto, ct, report.Id);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "כשל בעיבוד דיווח {ReportId} מהתור עבור ErrorCode {ErrorCode}", report.Id, dto?.ErrorCode);
            await MoveToDeadLetterAsync(report, dto, ex);
        }
    }

    // מעבר אחד מהתור ל-Dead-Letter, ש-FailedIncidentRetryWorker מנסה ממנו שוב.
    // אם גם זה נכשל (המסד למטה) השורה פשוט נשארת בתור עד שתוקף התפיסה יפוג
    private async Task MoveToDeadLetterAsync(PendingIncidentReport report, CreateIncidentDto? dto, Exception ex)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tenantId = dto?.TenantId ?? "";
            context.FailedIncidentIngestions.Add(new FailedIncidentIngestion
            {
                // ה-tenant של דיווח אנונימי מגיע מ-header ויכול להיות ארוך מהעמודה.
                // בלי הקיצור השורה לא הייתה עוברת לעולם והתור היה מנסה אותה לנצח
                TenantId = tenantId[..Math.Min(tenantId.Length, MaxTenantIdLength)],
                DtoJson = report.DtoJson,
                ErrorMessage = $"{ex.GetType().Name}: {ex.Message}",
            });
            context.PendingIncidentReports.Remove(new PendingIncidentReport { Id = report.Id });
            await context.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            // השורה כבר לא בתור: שרת אחר סיים לעבד אותה, ואין מה לשמור
            logger.LogInformation("דיווח {ReportId} כבר עובד על ידי שרת אחר", report.Id);
        }
        catch (Exception dlqEx)
        {
            logger.LogError(dlqEx, "דיווח {ReportId} נשאר בתור - ייעשה ניסיון נוסף", report.Id);
        }
    }
}
