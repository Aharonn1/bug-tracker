using System.Text.RegularExpressions;
using Azure.Identity;
using Azure.Monitor.Query;
using MyBackendApi.Models.DTOs.Telemetry;

namespace MyBackendApi.Services.Core;

public class OpsInsightsService
{
    private readonly LogsQueryClient? _client;
    private readonly string? _workspaceId;
    private readonly ILogger<OpsInsightsService> _logger;

    public OpsInsightsService(IConfiguration configuration, ILogger<OpsInsightsService> logger)
    {
        _logger = logger;
        _workspaceId = configuration["Monitoring:WorkspaceId"];

        var tenantId = configuration["Monitoring:TenantId"];
        var clientId = configuration["Monitoring:ClientId"];
        var clientSecret = configuration["Monitoring:ClientSecret"];

        if (!string.IsNullOrEmpty(tenantId) && !string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(clientSecret))
        {
            var credential = new ClientSecretCredential(tenantId, clientId, clientSecret);
            _client = new LogsQueryClient(credential);
        }
    }

    public static bool IsTraceId(string? value) => value is not null && Regex.IsMatch(value, @"^[0-9a-f]{32}\z");

    // כל מה ש-Application Insights שמר על פעולה אחת, לפי סדר הזמן: הבקשה, הקריאות
    // למסד ולשירותים אחרים, חריגות ואזהרות. null = Azure Monitor לא מוגדר.
    // שאילתות על הלוגים לא עולות כסף, רק שמירתם
    public async Task<IReadOnlyList<TraceEventDto>?> GetTraceAsync(string traceId, CancellationToken ct = default)
    {
        // המזהה נכנס לטקסט השאילתה, אז רק הקסדצימלי
        if (!IsTraceId(traceId)) throw new ArgumentException("מזהה מעקב לא תקין", nameof(traceId));
        if (_client is null || string.IsNullOrEmpty(_workspaceId)) return null;

        var query = $@"
            union
              (AppRequests | where OperationId == '{traceId}' | project TimeGenerated, StepKind='request', Title=Name, Detail=strcat('HTTP ', ResultCode), Success, DurationMs),
              (AppDependencies | where OperationId == '{traceId}' | project TimeGenerated, StepKind=iff(DependencyType has 'SQL', 'database', 'dependency'), Title=iff(isempty(Target), Name, Target), Detail=Data, Success, DurationMs),
              (AppExceptions | where OperationId == '{traceId}' | project TimeGenerated, StepKind='exception', Title=ExceptionType, Detail=OuterMessage, Success=false, DurationMs=real(null)),
              (AppTraces | where OperationId == '{traceId}' and SeverityLevel >= 2 | project TimeGenerated, StepKind='log', Title=Message, Detail='', Success=SeverityLevel < 3, DurationMs=real(null))
            | order by TimeGenerated asc
            | take 200";

        // 30 יום = כל תקופת השמירה של הלוגים
        var response = await _client.QueryWorkspaceAsync(_workspaceId, query, new QueryTimeRange(TimeSpan.FromDays(30)), cancellationToken: ct);

        return response.Value.Table.Rows.Select(row => new TraceEventDto(
            row.GetDateTimeOffset("TimeGenerated") ?? default,
            row.GetString("StepKind"),
            row.GetString("Title"),
            row.GetString("Detail"),
            row.GetBoolean("Success") ?? true,
            row.GetDouble("DurationMs"))).ToList();
    }

    public async Task<OpsSummaryDto?> GetSummaryAsync(TimeSpan window, CancellationToken ct = default)
    {
        if (_client is null || string.IsNullOrEmpty(_workspaceId))
        {
            _logger.LogWarning("Azure Monitor לא מוגדר - חסרים פרטי התחברות (Monitoring:TenantId/ClientId/ClientSecret/WorkspaceId)");
            return null;
        }

        // ב-Application Insights מסוג workspace-based, כשקוראים ל-Log Analytics
        // workspace ישירות שם הטבלה הוא AppRequests (לא requests כמו בתצוגת ה-Logs
        // הקלאסית של משאב ה-App Insights עצמו), עם עמודות Success/DurationMs.
        // משתמשים ב-median (percentile 50) ולא בממוצע, כי בקשות בודדות שהלקוח
        // מתנתק מהן (למשל timeout) יכולות להירשם עם DurationMs קיצוני שמעוות ממוצע רגיל
        const string query = @"
            AppRequests
            | summarize Total = count(), Failed = countif(Success == false), MedianDuration = percentile(DurationMs, 50)";

        var response = await _client.QueryWorkspaceAsync(_workspaceId, query, new QueryTimeRange(window), cancellationToken: ct);

        var row = response.Value.Table.Rows.FirstOrDefault();
        if (row is null)
        {
            return new OpsSummaryDto(0, 0, 0, DateTimeOffset.UtcNow);
        }

        return new OpsSummaryDto(
            TotalRequests: row.GetInt64("Total") ?? 0,
            FailedRequests: row.GetInt64("Failed") ?? 0,
            MedianResponseTimeMs: row.GetDouble("MedianDuration") ?? 0,
            GeneratedAt: DateTimeOffset.UtcNow
        );
    }
}
