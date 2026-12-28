using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Common;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Models.DTOs.Responses;
using MyBackendApi.Models.DTOs.Telemetry;
using MyBackendApi.Services.Agent;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Diagnostics;
using MyBackendApi.Services.Interfaces;
using MyBackendApi.Services.Notifications;
using MyBackendApi.Services.Queues;
using MyBackendApi.Services.Tenancy;

namespace MyBackendApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class IncidentsController(
    IIncidentService incidentService,
    IncidentQueue queue,
    IRcaAgentService rcaAgentService,
    AzureServiceHealthReader serviceHealthReader,
    DeploymentHistoryService deploymentHistory,
    OpsInsightsService opsInsightsService,
    ICurrentTenantProvider tenantProvider,
    ICurrentUserProvider currentUserProvider,
    IUserDirectoryService userDirectoryService,
    DbOutageLog dbOutageLog,
    ILogger<IncidentsController> logger) : ControllerBase
{
    /// <summary>
    /// יומן זיכרון-בלבד של תקלות "אין גישה ל-DB" - לא נוגע ב-EF Core/SQL בכלל,
    /// כדי שיישאר זמין גם כשבסיס הנתונים עצמו למטה. אימות ה-JWT לא דורש DB
    /// (חתימה קריפטוגרפית בלבד), אז זה עובד כל עוד יש למשתמש טוקן תקף מלפני התקלה
    /// </summary>
    [HttpGet("db-outage-log")]
    [ProducesResponseType(typeof(IEnumerable<DbOutageEntry>), StatusCodes.Status200OK)]
    public IActionResult GetDbOutageLog()
    {
        return Ok(dbOutageLog.Snapshot());
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResultDto<IncidentResponseDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResultDto<IncidentResponseDto>>> GetIncidents(
        [FromQuery] bool? unresolvedOnly,
        [FromQuery] string? subsystem,
        [FromQuery] int page,
        [FromQuery] int pageSize,
        [FromQuery] IncidentSeverity? severity,
        [FromQuery] DateTime? createdOn,
        CancellationToken ct)
    {
        // Admin רואה את כל התקריות; משתמש רגיל רואה רק את אלו שקשורות לפעילות שלו
        var restrictToUserId = currentUserProvider.IsAdminOrAbove ? null : currentUserProvider.UserId;
        // מנהל/ת משרד (Admin, לא SiteAdmin) לא רואה תקריות ללא מדווח-עובד מזוהה -
        // ל-SiteAdmin עצמו יש ראות מלאה, גם לתקריות כאלה
        var excludeSiteAdminOnlyIncidents = currentUserProvider.IsAdmin && !currentUserProvider.IsSiteAdmin;
        var incidents = await incidentService.GetAllIncidentsAsync(
            unresolvedOnly, subsystem, restrictToUserId, excludeSiteAdminOnlyIncidents,
            page <= 0 ? 1 : page, pageSize <= 0 ? 50 : pageSize, severity, createdOn, ct);
        return Ok(incidents);
    }

    // המספרים והגרפים במסך התקלות - אותם כללי ראות בדיוק כמו הרשימה למעלה
    [HttpGet("stats")]
    [ProducesResponseType(typeof(IncidentStatsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetIncidentStats([FromQuery] bool unresolvedOnly, CancellationToken ct)
    {
        var restrictToUserId = currentUserProvider.IsAdminOrAbove ? null : currentUserProvider.UserId;
        var excludeSiteAdminOnlyIncidents = currentUserProvider.IsAdmin && !currentUserProvider.IsSiteAdmin;
        return Ok(await incidentService.GetIncidentStatsAsync(unresolvedOnly, restrictToUserId, excludeSiteAdminOnlyIncidents, ct));
    }

    // "סקירת משרדים" - SiteAdmin בלבד
    [HttpGet("offices")]
    [ProducesResponseType(typeof(IEnumerable<OfficeIncidentSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOfficeSummaries(CancellationToken ct)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול לגשת לנתון זה" });
        }

        return Ok(await incidentService.GetOfficeSummariesAsync(ct));
    }

    [HttpGet("offices/{tenantId}")]
    [ProducesResponseType(typeof(PagedResultDto<IncidentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOfficeIncidents(
        [FromRoute] string tenantId,
        CancellationToken ct,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול לגשת לנתון זה" });
        }

        return Ok(await incidentService.GetOfficeIncidentsAsync(tenantId, page, pageSize, ct));
    }

    // תג "חדשות מאז הביקור האחרון" בניווט - אותם כללי ראות בדיוק כמו הרשימה
    // המלאה למעלה, רק סופר מה-IncidentsLastViewedAt של המזמין ואילך
    [HttpGet("new-count")]
    [ProducesResponseType(typeof(NewIncidentsCountDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNewIncidentsCount(CancellationToken ct)
    {
        var restrictToUserId = currentUserProvider.IsAdminOrAbove ? null : currentUserProvider.UserId;
        var excludeSiteAdminOnlyIncidents = currentUserProvider.IsAdmin && !currentUserProvider.IsSiteAdmin;

        var lastViewedAt = await userDirectoryService.GetIncidentsLastViewedAtAsync(currentUserProvider.UserId!.Value, ct);
        // null (מעולם לא ביקר) => "עכשיו", לא MinValue - אחרת ביקור ראשון-אי-פעם
        // היה "מבריק" לרגע את כל ההיסטוריה לפני שה-mark-as-viewed מאפס אותו
        var since = lastViewedAt ?? DateTime.UtcNow;

        var count = await incidentService.GetNewIncidentsCountAsync(since, restrictToUserId, excludeSiteAdminOnlyIncidents, ct);
        return Ok(new NewIncidentsCountDto(count));
    }

    // תג המספר ליד "סקירת משרדים" בניווט - SiteAdmin בלבד, אותו עיקרון
    // כמו שאר העמודים חוצי-הלקוחות (FailedIncidentsController וכו')
    [HttpGet("offices-open-count")]
    [ProducesResponseType(typeof(NewIncidentsCountDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOfficesOpenIncidentsCount(CancellationToken ct)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול לגשת לנתון זה" });
        }

        var count = await incidentService.GetOfficesOpenIncidentsCountAsync(ct);
        return Ok(new NewIncidentsCountDto(count));
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(IncidentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IncidentResponseDto>> GetIncidentById(
        [FromRoute] long id,
        CancellationToken ct)
    {
        var restrictToUserId = currentUserProvider.IsAdminOrAbove ? null : currentUserProvider.UserId;
        var incident = await incidentService.GetIncidentByIdAsync(id, restrictToUserId, ct);
        return Ok(incident);
    }

    // אותה תקלה בכמה משרדים, כאירוע אחד. SiteAdmin בלבד: זה חוצה לקוחות
    [HttpGet("cross-office")]
    [ProducesResponseType(typeof(IEnumerable<CrossOfficeFaultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetCrossOfficeFaults(CancellationToken ct)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול לגשת לנתון זה" });
        }

        return Ok(await incidentService.GetCrossOfficeFaultsAsync(ct));
    }

    // מה קרה בשרת ובמסד בהופעה האחרונה של התקלה. SiteAdmin בלבד: אלה לוגים
    // פנימיים. 204 = אין מזהה מעקב, או שהגישה ל-Azure Monitor לא מוגדרת
    [HttpGet("{id:long}/trace")]
    [ProducesResponseType(typeof(IEnumerable<TraceEventDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetIncidentTrace([FromRoute] long id, CancellationToken ct)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול לגשת לנתון זה" });
        }

        var incident = await incidentService.GetIncidentByIdAsync(id, ct: ct);
        if (incident?.LastTraceId is not { } traceId) return NoContent();

        try
        {
            var events = await opsInsightsService.GetTraceAsync(traceId, ct);
            return events is null ? NoContent() : Ok(events);
        }
        catch (Exception ex) when (ex is Azure.RequestFailedException or Azure.Identity.AuthenticationFailedException)
        {
            logger.LogWarning(ex, "כשל בשליפת המעקב של תקרית {IncidentId} מ-Azure Monitor", id);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Azure Monitor לא זמין כרגע" });
        }
    }

    /// <summary>
    /// שער כניסה אסינכרוני (Fast Ingestion Gate) - קולט אירוע, דוחף לתור ומחזיר 202.
    /// AllowAnonymous בכוונה, על אף ש-[Authorize] חל על שאר הבקר: בדיוק תקלות
    /// חיבור/קריסה שקורות למי שעוד לא (או כבר לא) מחובר - למשל כשל בזמן ניסיון
    /// login עצמו - חייבות להצליח להתדווח, אחרת הן היו נעולות לנצח בתור המקומי
    /// (retry queue) של הלקוח בלי אפשרות אמיתית להגיע אלינו. ReportedByUserId
    /// פשוט נשאר null במקרה כזה - "לא מזוהה" בממשק, לא שגיאת דיווח
    /// </summary>
    [HttpPost("ingest")]
    [AllowAnonymous]
    [EnableRateLimiting("ingest")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> IngestIncident(
        [FromBody] CreateIncidentDto dto,
        CancellationToken ct)
    {
        // מחליפים כאן (בזמן שיש עדיין HttpContext) את ה-TenantId שהלקוח שלח בגוף
        // הבקשה בזה שמזוהה מה-header המהימן - כך שה-Worker שמעבד את התור מאוחר
        // יותר (בלי HttpContext משלו) יקבל כבר ערך מהימן ולא צריך "לנחש" מי הלקוח.
        // אותו הדבר לגבי ReportedByUserId - נלקח מה-JWT כאן ולא מגוף הבקשה
        var trustedDto = dto with { TenantId = tenantProvider.TenantId, ReportedByUserId = currentUserProvider.UserId };

        // רק במשרדי הבדיקה: הכתובת שממנה הדיווח הגיע בפועל, כדי להוכיח שהמשרדים
        // דיווחו ממחשבים שונים. בשאר המשרדים כתובת IP היא מידע אישי ולא נשמרת
        if (IncidentNotificationService.IsTestOffice(trustedDto.TenantId))
        {
            trustedDto = trustedDto with
            {
                RawPayload = JsonSerializer.Serialize(new { clientIp = TrustedClientIp.Resolve(HttpContext) })
            };
        }

        // שורה אחת בטבלת התור - 202 חוזר רק אחרי שהדיווח נשמר, והעיבוד עצמו קורה ברקע
        await queue.QueueIncidentAsync(trustedDto, ct);
        return Accepted(new { message = "Incident queued for processing and automated RCA." });
    }

    [HttpPatch("{id:long}/resolve")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResolveIncident(
        [FromRoute] long id,
        [FromBody] ResolveIncidentDto? dto,
        CancellationToken ct)
    {
        var restrictToUserId = currentUserProvider.IsAdminOrAbove ? null : currentUserProvider.UserId;
        await incidentService.MarkAsResolvedAsync(id, restrictToUserId, dto?.ResolutionNotes, ct);
        return NoContent();
    }

    [HttpPost("{id:long}/diagnose-agent")]
    [EnableRateLimiting("ai-investigate")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> DiagnoseWithAgent(
        [FromRoute] long id,
        [FromQuery] bool force,
        CancellationToken ct)
    {
        var restrictToUserId = currentUserProvider.IsAdminOrAbove ? null : currentUserProvider.UserId;
        var incident = await incidentService.GetIncidentByIdAsync(id, restrictToUserId, ct);

        // שתי העובדות-עזר הבאות (לא חלק מהליבה) עברו ל-AzureIncidentAiContext
        // משותף, כי אותה לוגיקה בדיוק רצה עכשיו גם אוטומטית ברקע עבור תקריות
        // AZURE_PLATFORM_ISSUE חדשות - ראו IncidentService.CreateNewIncidentAsync
        var azureServiceHealthSummary = await AzureIncidentAiContext.GetActiveServiceHealthSummaryAsync(
            serviceHealthReader, logger, id, ct);

        var deployContextSummary = await AzureIncidentAiContext.GetDeployContextSummaryAsync(
            deploymentHistory, incident!.CodeLocationFilePath, incident.CreatedAt, id, logger, ct);

        var report = await rcaAgentService.AnalyzeAndRemediateIncidentAsync(
            id,
            incident!.ErrorCode,
            incident.ErrorMessage,
            incident.Category,
            incident.Subsystem,
            incident.HebrewDescription,
            incident.CaseNumber,
            incident.ResolutionPlaybook,
            incident.StackTrace,
            incident.CodeLocationFilePath,
            incident.CodeLocationLine,
            incident.CodeLocationRef,
            azureServiceHealthSummary,
            deployContextSummary,
            incident.IsResolved,
            incident.ResolutionNotes,
            incident.OccurrencesCount,
            incident.LastSeenAt,
            forceRefresh: force,
            ct: ct);

        // שומר את הדוח הזה בדיוק באותו מקום שבו נשמר דוח אוטומטי (AutoRcaReport) -
        // כך שלחיצה חוזרת על "חקור" על התקרית הזו (ראו useAgentDiagnosis.ts)
        // תציג אותו מיד, בלי לקרוא שוב ל-rcaAgentService בכלל
        await incidentService.SaveAgentReportAsync(id, report, ct);

        return Ok(new
        {
            incidentId = incident.IncidentId,
            errorCode = incident.ErrorCode,
            caseNumber = incident.CaseNumber,
            agentReport = report,
            analyzedAt = DateTimeOffset.UtcNow
        });
    }
}