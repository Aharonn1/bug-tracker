using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Models.DTOs.Telemetry;
using MyBackendApi.Services.Agent;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Plugins;
using MyBackendApi.Services.Queues;
using MyBackendApi.Services.Tenancy;

namespace MyBackendApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TelemetryController(
    TelemetryAnalysisService analysisService,
    IncidentQueue queue,
    OpsInsightsService opsInsightsService,
    AzureSqlMetricsService sqlMetricsService,
    AzureAppServiceMetricsService appServiceMetricsService,
    AzureServiceHealthReader serviceHealthReader,
    AzureAlertOccurrenceService alertOccurrenceService,
    AzureHealthNarrativeService healthNarrativeService,
    AzureLiveHealthNarrativeService liveHealthNarrativeService,
    DiagnosticPlugins diagnosticPlugins,
    InternetProviderDirectory internetProviders,
    InternetCheckService internetChecks,
    ICurrentTenantProvider tenantProvider,
    ICurrentUserProvider currentUserProvider,
    ILogger<TelemetryController> logger) : ControllerBase
{
    private const int MaxUploadTestBytes = 2 * 1024 * 1024 + 1024;
    private const int MaxDownloadTestKb = 5 * 1024;
    // אקראי, כדי שאי אפשר יהיה לדחוס אותו בדרך ולקבל מהירות מנופחת
    private static readonly byte[] DownloadTestChunk = RandomNumberGenerator.GetBytes(64 * 1024);

    // פתוח לכל משתמש מחובר (בלי בדיקת IsAdminOrAbove) - בשונה ממדדי ה-Azure
    // התשתיתיים למטה: זו שאלה שרלוונטית לכל עורך דין שמחכה להוריד קובץ
    // מנט המשפט, לא רק למנהל מערכת. אותו כלי בדיוק שה-RCA agent כבר מפעיל
    // (DiagnosticPlugins) - ראו RcaAgentService - רק נגיש כאן גם ישירות,
    // בלי לעבור דרך ניתוח תקרית שלמה
    [HttpGet("net-mishpat-status")]
    [ProducesResponseType(typeof(GatewayDiagnosticResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNetMishpatStatus()
    {
        var result = await diagnosticPlugins.CheckGovernmentGatewayLatencyAsync(TargetGateway.NetMishpat);
        return Ok(result);
    }

    // ספק האינטרנט והכתובת של מי ששואל, לפי הכתובת שממנה הגיעה הבקשה. לא נשמר
    [HttpGet("my-internet-provider")]
    [Authorize]
    [ProducesResponseType(typeof(InternetProviderDto), StatusCodes.Status200OK)]
    public IActionResult GetMyInternetProvider()
    {
        var address = TrustedClientIp.Resolve(HttpContext);
        return Ok(new InternetProviderDto(internetProviders.Find(address), address, internetProviders.LoadError));
    }

    // הדפדפן שואל כל רבע שעה אם תורו להריץ את הבדיקה האוטומטית. השעות נקבעות בשרת
    [HttpPost("claim-internet-report")]
    [Authorize]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    public async Task<IActionResult> ClaimInternetReport(CancellationToken ct) =>
        Ok(await internetChecks.TryClaimReportAsync(tenantProvider.TenantId, TrustedClientIp.Resolve(HttpContext), ct));

    [HttpPost("internet-report")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SaveInternetReport([FromBody] SaveInternetReportDto dto, CancellationToken ct)
    {
        await internetChecks.RecordReportAsync(
            tenantProvider.TenantId, currentUserProvider.UserId!.Value, TrustedClientIp.Resolve(HttpContext), dto, ct);
        return NoContent();
    }

    // "רק אצלי או בכל המשרד". מחזיר מספרים בלבד, בלי מי
    [HttpGet("my-office-internet")]
    [Authorize]
    [ProducesResponseType(typeof(OfficeInternetNowDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyOfficeInternet(CancellationToken ct) =>
        Ok(await internetChecks.GetOfficeNowAsync(
            tenantProvider.TenantId, currentUserProvider.UserId!.Value, TrustedClientIp.Resolve(HttpContext), ct));

    [HttpGet("office-internet-history")]
    [Authorize]
    [ProducesResponseType(typeof(OfficeInternetHistoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOfficeInternetHistory([FromQuery] string tenantId, CancellationToken ct) =>
        currentUserProvider.IsSiteAdmin ? Ok(await internetChecks.GetOfficeHistoryAsync(tenantId, ct)) : Forbid();

    // בדיקת מהירות הורדה. מהשרת הזה ולא מקובץ באתר הסטטי: משם נמדדו 25Mbps בחיבור של 95
    [HttpGet("download-test")]
    [Authorize]
    [EnableRateLimiting("download-test")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task DownloadTest([FromQuery] int kb, CancellationToken ct)
    {
        var remaining = Math.Clamp(kb, 1, MaxDownloadTestKb) * 1024;
        Response.ContentType = "application/octet-stream";
        Response.ContentLength = remaining;
        Response.Headers.CacheControl = "no-store";

        try
        {
            while (remaining > 0)
            {
                var size = Math.Min(remaining, DownloadTestChunk.Length);
                await Response.Body.WriteAsync(DownloadTestChunk.AsMemory(0, size), ct);
                remaining -= size;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // בחיבור איטי הדפדפן עוצר באמצע בכוונה, זו לא תקלה
        }
    }

    // בדיקת מהירות העלאה: קוראים את מה שהדפדפן שולח וזורקים, בלי לפענח ובלי לשמור
    [HttpPost("upload-test")]
    [Authorize]
    [RequestSizeLimit(MaxUploadTestBytes)]
    [EnableRateLimiting("upload-test")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> UploadTest(CancellationToken ct)
    {
        await Request.Body.CopyToAsync(Stream.Null, ct);
        return NoContent();
    }

    [HttpPost("probe")]
    [ProducesResponseType(typeof(TelemetryDiagnosticReport), StatusCodes.Status200OK)]
    public async Task<OkObjectResult> ProcessProbe(
        [FromBody] ClientTelemetryProbeDto dto,
        CancellationToken ct)
    {
        var report = analysisService.AnalyzeClientMetrics(dto);

        if (currentUserProvider.UserId is { } userId)
        {
            await internetChecks.RecordProbeAsync(tenantProvider.TenantId, userId, TrustedClientIp.Resolve(HttpContext), dto, report, ct);
        }

        if (report.StatusColor == "Red")
        {
            // TenantId נלקח מה-header המהימן (כמו ב-IncidentsController), לא מגוף
            // הבקשה - כאן היה אותו פער אמון שתוקן כבר בנתיב הקליטה הרגיל.
            //
            // ה-ErrorMessage הוא גם הקלט לחישוב ה-Fingerprint (ErrorDeduplicationService).
            // בעבר כלל את ה-latency המדויק (או אפילו מעוגל ל-500ms) - מספר ששונה
            // כמעט בכל בדיקה, ולכן כל בדיקה יצרה תקרית נפרדת במקום שדיווחים חוזרים
            // על אותה בעיה יצטברו לתקרית אחת. ה-station עדיין לא ממומש בפועל בפרונט
            // (תמיד null) כך שגם הוא לא עזר לבידול. ההודעה עכשיו קבועה וגנרית -
            // המספר המדויק עדיין נשמר, רק ב-RawPayload, שלא משפיע על ה-Fingerprint
            try
            {
                await queue.QueueIncidentAsync(new CreateIncidentDto(
                    TenantId: tenantProvider.TenantId,
                    ErrorCode: report.IsIssueLocalToClient ? "CLIENT_NETWORK_DEGRADED" : "SERVER_SLOW_FOR_CLIENT",
                    CaseNumber: null,
                    ExternalReferenceId: null,
                    ClientStationId: dto.StationId,
                    UserId: null,
                    ErrorMessage: report.IsIssueLocalToClient ? "Client network latency degraded" : "Our server is slow while the client's internet is fine",
                    StackTrace: null,
                    RawPayload: $"Exact latency: {dto.LatencyMs}ms ({dto.EffectiveConnectionType}), failed pings: {dto.PingFailures}/{dto.PingAttempts}, Google: {dto.ExternalLatencyMs}ms, station: {dto.StationId ?? "unknown"}",
                    ReportedByUserId: currentUserProvider.UserId
                ), ct);
            }
            catch (IncidentQueueUnavailableException ex)
            {
                // תוצאת הבדיקה לא תלויה במסד, אז המשתמש מקבל אותה גם כשהתיעוד נכשל
                logger.LogWarning(ex, "איטיות רשת אצל לקוח לא תועדה - התור לא זמין");
            }
        }

        return Ok(report);
    }

    [HttpGet("ops-summary")]
    [ProducesResponseType(typeof(OpsSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> GetOpsSummary(
        [FromQuery] int minutes,
        CancellationToken ct)
    {
        var window = TimeSpan.FromMinutes(minutes <= 0 ? 60 : minutes);
        var summary = await opsInsightsService.GetSummaryAsync(window, ct);

        return summary is not null ? Ok(summary) : NoContent();
    }

    // מנהלים בלבד - מדדי Azure SQL נחשבים מידע תשתיתי פנימי, לא רלוונטי למשתמש רגיל
    [HttpGet("sql-health-metrics")]
    [ProducesResponseType(typeof(SqlHealthMetricsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSqlHealthMetrics(
        [FromQuery] int hours,
        CancellationToken ct)
    {
        if (!currentUserProvider.IsAdminOrAbove)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל מערכת יכול לגשת למדדי Azure" });
        }

        var window = TimeSpan.FromHours(hours <= 0 ? 24 : hours);
        var metrics = await sqlMetricsService.GetSqlHealthAsync(window, ct);
        if (metrics?.DiagnosticSummary is { } diagnostics && !currentUserProvider.IsSiteAdmin)
        {
            metrics = metrics with { DiagnosticSummary = diagnostics with { Errors = null } };
        }

        return metrics is not null ? Ok(metrics) : NoContent();
    }

    // מנהלים בלבד - אותו שיקול כמו sql-health-metrics
    [HttpGet("app-service-health-metrics")]
    [ProducesResponseType(typeof(AppServiceHealthMetricsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAppServiceHealthMetrics(
        [FromQuery] int hours,
        CancellationToken ct)
    {
        if (!currentUserProvider.IsAdminOrAbove)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל מערכת יכול לגשת למדדי Azure" });
        }

        var window = TimeSpan.FromHours(hours <= 0 ? 24 : hours);
        var metrics = await appServiceMetricsService.GetAppServiceHealthAsync(window, ct);

        return metrics is not null ? Ok(metrics) : NoContent();
    }

    // SiteAdmin בלבד - אותו שיקול כמו azure-health-narrative (עלות AI אמיתית
    // לכל קריאה, לא רק קריאת-מידע). בניגוד לחודשי, אין שמירה ב-DB כאן בכלל -
    // "24 שעות אחרונות" הוא חלון נע חי, ה-AzureLiveHealthNarrativeService
    // משתמש במטמון-זיכרון קצר (10 דק') במקום
    [HttpPost("sql-health-narrative")]
    [EnableRateLimiting("ai-investigate")]
    [ProducesResponseType(typeof(AzureHealthNarrativeDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSqlHealthNarrative(
        [FromQuery] int hours,
        [FromQuery] bool force,
        CancellationToken ct)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול להפעיל הסבר AI על בריאות Azure" });
        }

        var window = TimeSpan.FromHours(hours <= 0 ? 24 : hours);
        var metrics = await sqlMetricsService.GetSqlHealthAsync(window, ct);
        if (metrics is null) return NoContent();

        var narrative = await liveHealthNarrativeService.SummarizeSqlAsync(metrics, force, ct);
        return Ok(narrative);
    }

    // SiteAdmin בלבד - אותו עיקרון בדיוק כמו sql-health-narrative
    [HttpPost("app-service-health-narrative")]
    [EnableRateLimiting("ai-investigate")]
    [ProducesResponseType(typeof(AzureHealthNarrativeDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAppServiceHealthNarrative(
        [FromQuery] int hours,
        [FromQuery] bool force,
        CancellationToken ct)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול להפעיל הסבר AI על בריאות Azure" });
        }

        var window = TimeSpan.FromHours(hours <= 0 ? 24 : hours);
        var metrics = await appServiceMetricsService.GetAppServiceHealthAsync(window, ct);
        if (metrics is null) return NoContent();

        var narrative = await liveHealthNarrativeService.SummarizeAppServiceAsync(metrics, force, ct);
        return Ok(narrative);
    }

    // מנהלים בלבד - אותו שיקול כמו שאר מדדי ה-Azure. שונה מהותית מהם: זו לא
    // שאילתת מדדים על משאב שלנו, אלא "האם ל-Azure עצמו יש תקלה מוכרזת"
    [HttpGet("azure-service-health")]
    [ProducesResponseType(typeof(AzureServiceHealthDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAzureServiceHealth(CancellationToken ct)
    {
        if (!currentUserProvider.IsAdminOrAbove)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל מערכת יכול לגשת לסטטוס Azure Service Health" });
        }

        var health = await serviceHealthReader.GetActiveEventsAsync(ct);
        return health is not null ? Ok(health) : NoContent();
    }

    // מנהלים בלבד - מגמה חודשית של בריאות Azure (ברירת מחדל: החודש הנוכחי,
    // עם אפשרות ניווט אחורה דרך year/month). משלב שני מקורות שונים לגמרי:
    // ספירת התרעות מדויקת מ-AzureAlertOccurrences (בלי מגבלת שמירה - נשמר
    // ב-DB שלנו לתמיד), ומדדי ביצועים גולמיים מ-Azure Monitor/Log Analytics
    // (כפופים למגבלות השמירה של Azure עצמו - 93 יום למדדים, 30 יום ל-Log
    // Analytics - חודש ישן מדי פשוט יחזיר null שם, לא תקלה)
    [HttpGet("azure-health-monthly")]
    [ProducesResponseType(typeof(AzureHealthMonthlyDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAzureHealthMonthly(
        [FromQuery] int? year,
        [FromQuery] int? month,
        CancellationToken ct)
    {
        if (!currentUserProvider.IsAdminOrAbove)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל מערכת יכול לגשת לנתוני בריאות Azure" });
        }

        var (y, m) = ResolveYearMonth(year, month);
        var data = await BuildMonthlyHealthDtoAsync(y, m, ct);
        return Ok(data);
    }

    // SiteAdmin בלבד - מחמיר יותר מאשר IsAdminOrAbove שחל על שאר עמוד ה-Azure
    // (החלטה מפורשת): זו לא עוד תצוגת-מידע, זו הפעלה בפועל של Azure OpenAI
    // בתשלום אמיתי - נרצה מעגל קטן ככל האפשר של מי שיכול להפעיל אותה.
    // ai-investigate: אותו policy בדיוק כמו diagnose-agent - אותה סיבה
    // בדיוק (עלות אמיתית לכל קריאה), אין צורך ב-policy נפרד
    [HttpPost("azure-health-narrative")]
    [EnableRateLimiting("ai-investigate")]
    [ProducesResponseType(typeof(AzureHealthNarrativeDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAzureHealthNarrative(
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromQuery] bool force,
        CancellationToken ct)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול להפעיל הסבר AI על בריאות Azure" });
        }

        var (y, m) = ResolveYearMonth(year, month);
        var data = await BuildMonthlyHealthDtoAsync(y, m, ct);
        var narrative = await healthNarrativeService.GetOrGenerateAsync(y, m, data, force, ct);
        return Ok(narrative);
    }

    private static (int Year, int Month) ResolveYearMonth(int? year, int? month)
    {
        var now = DateTime.UtcNow;
        var y = year is > 0 ? year.Value : now.Year;
        var m = month is >= 1 and <= 12 ? month.Value : now.Month;
        return (y, m);
    }

    private async Task<AzureHealthMonthlyDto> BuildMonthlyHealthDtoAsync(int y, int m, CancellationToken ct)
    {
        var occurrenceSummary = await alertOccurrenceService.GetMonthlySummaryAsync(y, m, ct);

        var start = new DateTimeOffset(new DateTime(y, m, 1, 0, 0, 0, DateTimeKind.Utc));
        var end = start.AddMonths(1);

        AppServiceHealthMetricsDto? appServiceMetrics = null;
        try
        {
            appServiceMetrics = await appServiceMetricsService.GetAppServiceHealthForRangeAsync(start, end, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "לא ניתן היה לקבל מדדי App Service חודשיים ({Year}-{Month}) - ממשיכים בלי זה", y, m);
        }

        SqlHealthMetricsDto? sqlMetrics = null;
        try
        {
            sqlMetrics = await sqlMetricsService.GetSqlHealthForRangeAsync(start, end, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "לא ניתן היה לקבל מדדי SQL חודשיים ({Year}-{Month}) - ממשיכים בלי זה", y, m);
        }

        return new AzureHealthMonthlyDto(occurrenceSummary, appServiceMetrics, sqlMetrics);
    }
}