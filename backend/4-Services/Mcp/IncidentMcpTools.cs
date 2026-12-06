using System.ComponentModel;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;
using MyBackendApi.Data;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Core;

namespace MyBackendApi.Services.Mcp;

// כלי MCP לקריאה-בלבד (שלב 1 מתוך 2 - שלב 2 יוסיף OAuth2+PKCE מול Entra ID;
// זה לא חלק מהיקף השלב הזה) - מאפשרים לעוזר AI חיצוני של הלקוח (Claude/
// ChatGPT וכו', מחובר כ-"custom connector" עם JWT קיים שהלקוח מדביק ידנית
// כ-Bearer token) לשאול שאלות על התקריות של *המשרד שלו בלבד*.
//
// בידוד הלקוחות כאן "מגיע בחינם" מאותה סיבה שהוא מגיע בחינם בכל Controller
// אחר באפליקציה: context.SystemErrorIncidents עובר תמיד דרך ה-Global Query
// Filter ב-AppDbContext (TenantId == CurrentTenantId), ו-CurrentTenantId
// נגזר מה-claim tenantId שחתום בתוך ה-JWT של הבקשה הנוכחית (ראו
// HttpContextTenantProvider) - לא מפרמטר כלשהו שהכלי מקבל מה-LLM. אין כאן
// שום סינון תוספתי-ידני לפי Tenant בתוך הכלים עצמם, ובכוונה: אם מישהו
// יסיר את זה בטעות מ-AppDbContext בעתיד, רוצים שזה יישבר *בכל* ה-API,
// לא רק כאן - נקודת-אמת יחידה, לא כפולה
[McpServerToolType]
public class IncidentMcpTools(AppDbContext context, ErrorCatalogCacheService catalogCache, McpAuditLogger auditLogger)
{
    // תקרה סבירה לתגובה שעוזר AI חוצני מקבל בבת-אחת - גם מהירה וגם לא
    // "מציפה" את חלון ההקשר שלו בעשרות/מאות שורות שהוא לא יוכל להתייחס
    // אליהן בפועל. מי שצריך יותר יכול לצמצם לטווח ימים קטן יותר (list_recent_incidents)
    private const int MaxResultsPerCall = 50;

    [McpServerTool(Name = "list_open_incidents"), Description(
        "Lists the calling user's own office (tenant) currently open (unresolved) incidents, most recent first. " +
        "Use this to get an overview of what is currently broken or unresolved.")]
    public Task<string> ListOpenIncidents(CancellationToken ct) =>
        ExecuteToolAsync("list_open_incidents", async () =>
        {
            var incidents = await context.SystemErrorIncidents
                .AsNoTracking()
                .Where(i => !i.IsResolved)
                .OrderByDescending(i => i.CreatedAt)
                .Take(MaxResultsPerCall)
                .ToListAsync(ct);

            if (incidents.Count == 0)
            {
                return "No open incidents found for this office.";
            }

            return await FormatIncidentListAsync(incidents, ct);
        }, ct);

    [McpServerTool(Name = "get_incident_by_case_number"), Description(
        "Gets the full details of a single incident belonging to the calling user's own office (tenant), " +
        "looked up by its case number. Returns 'not found' if no such case number exists for this office " +
        "(including if the case number belongs to a different office/tenant - it is never disclosed as existing).")]
    public Task<string> GetIncidentByCaseNumber(
        [Description("The case number to look up, exactly as it appears in the system.")] string caseNumber,
        CancellationToken ct) =>
        ExecuteToolAsync("get_incident_by_case_number", async () =>
        {
            if (string.IsNullOrWhiteSpace(caseNumber))
            {
                return "No case number was provided.";
            }

            // Where (לא FindAsync) כדי שה-Global Query Filter של ה-Tenant יחול -
            // תקרית עם מספר תיק תואם אך מ-tenant אחר פשוט לא מופיעה בתוצאה, כך
            // ש"לא נמצא" ו-"קיים בלקוח אחר" חוזרים זהים - בלי שום דליפת קיום
            var incident = await context.SystemErrorIncidents
                .AsNoTracking()
                .Include(i => i.Details)
                .FirstOrDefaultAsync(i => i.CaseNumber == caseNumber, ct);

            if (incident is null)
            {
                return $"No incident found with case number '{caseNumber}' for this office.";
            }

            var catalog = await catalogCache.GetByCodeAsync(incident.ErrorCode, ct);
            return FormatIncidentDetail(incident, catalog);
        }, ct);

    [McpServerTool(Name = "list_recent_incidents"), Description(
        "Lists incidents reported by the calling user's own office (tenant) within a recent time window, " +
        "most recent first (both open and resolved incidents are included). " +
        "Use the 'days' parameter to control how far back to look (default 7 days).")]
    public Task<string> ListRecentIncidents(
        [Description("How many days back to look for incidents. Defaults to 7 if not provided.")] int? days,
        CancellationToken ct) =>
        ExecuteToolAsync("list_recent_incidents", async () =>
        {
            // גבולות סבירים - שלילי/אפס לא הגיוני (היה מחזיר כלום או שגיאה),
            // וטווח עצום (נניח "100000 ימים") הוא בפועל ניסיון לעקוף את
            // ה-MaxResultsPerCall דרך "לקחת הכל" - לא שימוש לגיטימי בפרמטר הזה
            var effectiveDays = Math.Clamp(days ?? 7, 1, 365);
            var since = DateTime.UtcNow.AddDays(-effectiveDays);

            var incidents = await context.SystemErrorIncidents
                .AsNoTracking()
                .Where(i => i.CreatedAt >= since)
                .OrderByDescending(i => i.CreatedAt)
                .Take(MaxResultsPerCall)
                .ToListAsync(ct);

            if (incidents.Count == 0)
            {
                return $"No incidents found for this office in the last {effectiveDays} day(s).";
            }

            var header = $"Incidents from the last {effectiveDays} day(s):\n\n";
            return header + await FormatIncidentListAsync(incidents, ct);
        }, ct);

    // נקודת-מעבר יחידה לכל שלושת הכלים למעלה - כך ש-McpAuditLogger.LogAsync
    // נקרא בדיוק פעם אחת לכל קריאת כלי (הצלחה או כישלון), בלי לשכפל את
    // try/finally הזה שלוש פעמים inline. חריגה מה-action ממשיכה לצאת
    // (הכלי עדיין "נכשל" מבחינת ה-MCP client) אחרי שהביקורת נכתבה
    private async Task<string> ExecuteToolAsync(string toolName, Func<Task<string>> action, CancellationToken ct)
    {
        var success = false;
        try
        {
            var result = await action();
            success = true;
            return result;
        }
        finally
        {
            await auditLogger.LogAsync(toolName, success, ct);
        }
    }

    private async Task<string> FormatIncidentListAsync(List<SystemErrorIncident> incidents, CancellationToken ct)
    {
        var catalogs = await catalogCache.GetAllAsync(ct);

        var sb = new StringBuilder();
        sb.Append($"Found {incidents.Count} incident(s):\n");
        foreach (var incident in incidents)
        {
            sb.Append('\n');
            sb.Append(FormatIncidentSummary(incident, catalogs.GetValueOrDefault(incident.ErrorCode)));
        }

        return sb.ToString();
    }

    private static string FormatIncidentSummary(SystemErrorIncident i, ErrorCatalog? catalog)
    {
        var description = catalog?.HebrewDescription ?? i.ErrorMessage;
        var status = i.IsResolved ? "resolved" : "open";
        var caseNumber = i.CaseNumber ?? "(none)";

        return $"- Case {caseNumber} | {i.ErrorCode} | {status} | {description} | " +
               $"occurrences: {i.OccurrencesCount} | created: {i.CreatedAt:yyyy-MM-dd HH:mm} UTC | " +
               $"last seen: {i.LastSeenAt:yyyy-MM-dd HH:mm} UTC";
    }

    private static string FormatIncidentDetail(SystemErrorIncident i, ErrorCatalog? catalog)
    {
        var description = catalog?.HebrewDescription ?? i.ErrorMessage;
        var sb = new StringBuilder();
        sb.AppendLine($"Case number: {i.CaseNumber ?? "(none)"}");
        sb.AppendLine($"Error code: {i.ErrorCode}");
        sb.AppendLine($"Description: {description}");
        sb.AppendLine($"Category / Subsystem: {catalog?.Category ?? "General"} / {catalog?.Subsystem ?? "Unknown"}");
        sb.AppendLine($"Status: {(i.IsResolved ? "Resolved" : "Open")}");
        sb.AppendLine($"Occurrences: {i.OccurrencesCount}");
        sb.AppendLine($"Created: {i.CreatedAt:yyyy-MM-dd HH:mm} UTC");
        sb.AppendLine($"Last seen: {i.LastSeenAt:yyyy-MM-dd HH:mm} UTC");
        if (i.IsResolved)
        {
            sb.AppendLine($"Resolved at: {i.ResolvedAt:yyyy-MM-dd HH:mm} UTC");
            if (!string.IsNullOrWhiteSpace(i.ResolutionNotes))
            {
                sb.AppendLine($"Resolution notes: {i.ResolutionNotes}");
            }
        }
        if (!string.IsNullOrWhiteSpace(i.Details?.AutoRcaReport))
        {
            sb.AppendLine($"Latest AI investigation report: {i.Details.AutoRcaReport}");
        }

        return sb.ToString();
    }
}
