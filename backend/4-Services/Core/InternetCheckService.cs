using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyBackendApi.Data;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Models.DTOs.Telemetry;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Notifications;
using MyBackendApi.Services.Queues;

namespace MyBackendApi.Services.Core;

public class InternetCheckService(
    AppDbContext context,
    InternetProviderDirectory internetProviders,
    IncidentQueue queue,
    IMemoryCache cache,
    ILogger<InternetCheckService> logger)
{
    public const int RetentionDays = 30;
    public const string ProviderFaultCode = "INTERNET_PROVIDER_FAULT";
    // תקלה אצל ספק לא שייכת למשרד. נרשמת על המשרד הראשי, כמו התראות Azure
    private const string PlatformTenantId = "default-tenant";

    // המשתמש מחכה לתשובה של הבדיקה, ומסד איטי לא אמור לעכב אותה
    private static readonly TimeSpan SaveTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan OfficeWindow = TimeSpan.FromHours(1);

    private const int MinOfficesForProviderFault = 3;
    private static readonly TimeSpan ProviderWindow = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ProviderAlertPause = TimeSpan.FromHours(1);

    // דוח מלא 3 פעמים ביום לכל משרד, בשעון ישראל
    private static readonly int[] ReportHours = [9, 12, 15];
    private static readonly TimeZoneInfo Israel = TimeZoneInfo.FindSystemTimeZoneById("Asia/Jerusalem");
    // אם המחשב שנבחר נסגר באמצע, אחרי הזמן הזה אפשר לבחור מחשב אחר
    private static readonly TimeSpan ReportClaim = TimeSpan.FromMinutes(10);
    private const int MaxReportsShown = 100;

    private static readonly Expression<Func<InternetCheck, bool>> IsProbe = c => c.Verdict == null && c.PingAttempts > 0;

    public async Task RecordProbeAsync(
        string tenantId, int userId, string ipAddress, ClientTelemetryProbeDto probe, TelemetryDiagnosticReport report, CancellationToken ct)
    {
        var check = new InternetCheck
        {
            TenantId = tenantId,
            UserId = userId,
            Provider = internetProviders.Find(ipAddress),
            LatencyMs = probe.PingFailures < probe.PingAttempts ? probe.LatencyMs : null,
            PingAttempts = probe.PingAttempts,
            PingFailures = probe.PingFailures,
            Problem = !TelemetryAnalysisService.IsNetworkProblem(probe) ? InternetProblem.None
                : report.IsIssueLocalToClient ? InternetProblem.Client : InternetProblem.Server,
        };

        // תיעוד בלבד: כישלון כאן לא מונע מהמשתמש לקבל את תוצאת הבדיקה
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(SaveTimeout);
        try
        {
            context.InternetChecks.Add(check);
            await context.SaveChangesAsync(timeout.Token);
            if (check.Problem == InternetProblem.Client) await ReportProviderFaultAsync(check.Provider, timeout.Token);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "בדיקת אינטרנט לא נשמרה");
        }
    }

    public async Task RecordReportAsync(string tenantId, int userId, string ipAddress, SaveInternetReportDto report, CancellationToken ct)
    {
        context.InternetChecks.Add(new InternetCheck
        {
            TenantId = tenantId,
            UserId = userId,
            Provider = internetProviders.Find(ipAddress),
            Verdict = report.Verdict,
            Automatic = report.Automatic,
            LatencyMs = report.LatencyMs,
            ExternalLatencyMs = report.ExternalLatencyMs,
            PingAttempts = report.PingAttempts,
            PingFailures = report.PingFailures,
            DownloadMbps = report.DownloadMbps,
            UploadMbps = report.UploadMbps,
            GatewayStatus = report.GatewayStatus,
        });
        await context.SaveChangesAsync(ct);
    }

    // null = עוד לא הגיעה השעה הראשונה של היום
    public static DateTime? LatestReportTimeUtc(DateTime utcNow)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(utcNow, Israel);
        var hour = ReportHours.LastOrDefault(h => h <= local.Hour);
        return hour == 0 ? null : TimeZoneInfo.ConvertTimeToUtc(local.Date.AddHours(hour), Israel);
    }

    // true למחשב אחד בלבד בכל משרד ובכל קו. משרד שלם שמודד מהירות יחד על אותו קו
    // היה מאט את עצמו, ומקבל מספרים נמוכים מהאמת
    public async Task<bool> TryClaimReportAsync(string tenantId, string ipAddress, CancellationToken ct)
    {
        if (LatestReportTimeUtc(DateTime.UtcNow) is not { } since) return false;

        var provider = internetProviders.Find(ipAddress);
        var claimKey = $"InternetReport:{tenantId}:{provider}";
        if (cache.TryGetValue(claimKey, out _)) return false;
        cache.Set(claimKey, true, ReportClaim);

        return !await context.InternetChecks.AnyAsync(
            c => c.TenantId == tenantId && c.CheckedAt >= since && c.Provider == provider && c.Verdict != null, ct);
    }

    // כמה משרדים שונים של אותו ספק בבעיה באותו זמן: התקלה אצל הספק. דורשים גם שהם
    // יהיו לפחות חצי ממי שנבדק, כי בספק גדול תמיד יש כמה משרדים עם Wi-Fi חלש
    private async Task ReportProviderFaultAsync(string? provider, CancellationToken ct)
    {
        var alertKey = $"ProviderFault:{provider}";
        if (provider is null || cache.TryGetValue(alertKey, out _)) return;

        var since = DateTime.UtcNow - ProviderWindow;
        var offices = await context.InternetChecks
            .Where(IsProbe)
            .Where(c => c.Provider == provider && c.CheckedAt > since)
            .GroupBy(c => c.TenantId)
            .Select(g => new { TenantId = g.Key, HasProblem = g.Any(c => c.Problem == InternetProblem.Client) })
            .ToListAsync(ct);

        offices.RemoveAll(o => IncidentNotificationService.IsTestOffice(o.TenantId));
        var affected = offices.Where(o => o.HasProblem).Select(o => o.TenantId).Order().ToList();
        if (affected.Count < MinOfficesForProviderFault || affected.Count * 2 < offices.Count) return;

        await queue.QueueIncidentAsync(new CreateIncidentDto(
            TenantId: PlatformTenantId,
            ErrorCode: ProviderFaultCode,
            CaseNumber: null,
            ExternalReferenceId: null,
            ClientStationId: null,
            UserId: null,
            // חלק מה-Fingerprint: תקרית אחת לכל ספק. המשרדים משתנים ולכן הם ב-RawPayload
            ErrorMessage: $"חשד לתקלה אצל ספק האינטרנט {provider}",
            StackTrace: null,
            RawPayload: JsonSerializer.Serialize(new { affectedOffices = affected, checkedOffices = offices.Count })), ct);
        cache.Set(alertKey, true, ProviderAlertPause);
    }

    // רק מי שמחובר דרך אותו ספק: עובד מהבית גולש בקו אחר, וההשוואה אליו לא אומרת כלום
    public async Task<OfficeInternetNowDto> GetOfficeNowAsync(string tenantId, int userId, string ipAddress, CancellationToken ct)
    {
        var provider = internetProviders.Find(ipAddress);
        var since = DateTime.UtcNow - OfficeWindow;
        var checks = await context.InternetChecks
            .Where(IsProbe)
            .Where(c => c.TenantId == tenantId && c.CheckedAt > since && c.UserId != userId && c.Provider == provider)
            .Select(c => new { c.UserId, c.CheckedAt, c.Problem })
            .ToListAsync(ct);

        var latest = checks.GroupBy(c => c.UserId).Select(g => g.MaxBy(c => c.CheckedAt)!).ToList();
        return new OfficeInternetNowDto(latest.Count, latest.Count(c => c.Problem == InternetProblem.Client));
    }

    public async Task<OfficeInternetHistoryDto> GetOfficeHistoryAsync(string tenantId, CancellationToken ct)
    {
        var since = DateTime.UtcNow.AddDays(-RetentionDays);
        var office = context.InternetChecks.Where(c => c.TenantId == tenantId && c.CheckedAt > since);
        var probes = office.Where(IsProbe);

        var hours = await probes
            .GroupBy(c => new { c.CheckedAt.Date, c.CheckedAt.Hour })
            .Select(g => new
            {
                g.Key.Date,
                g.Key.Hour,
                Checks = g.Count(),
                Client = g.Count(c => c.Problem == InternetProblem.Client),
                Server = g.Count(c => c.Problem == InternetProblem.Server),
            })
            .ToListAsync(ct);

        var reports = await office
            .Where(c => c.Verdict != null)
            .OrderByDescending(c => c.CheckedAt)
            .Take(MaxReportsShown)
            .Select(c => new InternetReportDto(
                c.Id, DateTime.SpecifyKind(c.CheckedAt, DateTimeKind.Utc),
                context.Users.Where(u => u.Id == c.UserId).Select(u => u.FullName).FirstOrDefault(),
                c.Provider, c.Verdict!, c.Automatic, c.LatencyMs, c.ExternalLatencyMs, c.PingAttempts, c.PingFailures,
                c.DownloadMbps, c.UploadMbps, c.GatewayStatus))
            .ToListAsync(ct);

        return new OfficeInternetHistoryDto(
            UsersChecked: await probes.Select(c => c.UserId).Distinct().CountAsync(ct),
            UsersWithProblem: await probes.Where(c => c.Problem == InternetProblem.Client).Select(c => c.UserId).Distinct().CountAsync(ct),
            AverageLatencyMs: await probes.AverageAsync(c => c.LatencyMs, ct),
            AverageDownloadMbps: await office.AverageAsync(c => c.DownloadMbps, ct),
            AverageUploadMbps: await office.AverageAsync(c => c.UploadMbps, ct),
            Hours: hours
                .OrderBy(h => h.Date).ThenBy(h => h.Hour)
                .Select(h => new InternetHourDto(DateTime.SpecifyKind(h.Date.AddHours(h.Hour), DateTimeKind.Utc), h.Checks, h.Client, h.Server))
                .ToList(),
            Reports: reports);
    }
}
