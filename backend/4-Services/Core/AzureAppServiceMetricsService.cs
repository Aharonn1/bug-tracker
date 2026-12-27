using Azure.Monitor.Query;
using Azure.Monitor.Query.Models;
using MyBackendApi.Models.DTOs.Telemetry;

namespace MyBackendApi.Services.Core;

// קורא ישירות ממדדי הפלטפורמה של ה-App Service (הבקאנד עצמו) - CPU, זיכרון,
// בקשות, שגיאות 5xx וזמן תגובה. אותו Service Principal כמו AzureSqlMetricsService,
// רק שהרשאת "Monitoring Reader" כבר מוקצית ברמת ה-resource group ולכן מכסה
// גם את המשאב הזה בלי הגדרה נוספת
public class AzureAppServiceMetricsService(IConfiguration configuration, AzureResourceMetricsReader reader, AzureResourceHealthReader healthReader, ILogger<AzureAppServiceMetricsService> logger)
{
    private readonly string? _resourceId = configuration["Monitoring:AppServiceResourceId"];
    // משאב נפרד מה-App Service עצמו - CpuPercentage/MemoryPercentage נמדדים
    // ברמת ה-Plan (Microsoft.Web/serverfarms), לא ברמת ה-site, בדיוק כמו
    // backend-cpu-high-alert/backend-memory-high-alert שמוגדרים על אותו משאב
    private readonly string? _planResourceId = configuration["Monitoring:AppServicePlanResourceId"];

    // לפי תיעוד Azure: CpuTime/Requests/Http5xx נתמכים רק כסכום, והשאר רק כממוצע
    private static readonly string[] AverageMetricNames = ["MemoryWorkingSet", "AverageResponseTime"];
    private static readonly string[] TotalMetricNames = ["CpuTime", "Requests", "Http5xx"];
    // HttpQueueLength קיים רק ברמת ה-Plan. כששאלו עליו את ה-site הוא תמיד חזר ריק
    private static readonly string[] PlanMetricNames = ["CpuPercentage", "MemoryPercentage", "HttpQueueLength"];

    public async Task<AppServiceHealthMetricsDto?> GetAppServiceHealthAsync(TimeSpan window, CancellationToken ct = default)
    {
        var metrics = await GetMetricsAsync(new QueryTimeRange(window), AzureResourceMetricsReader.LiveGranularity, ct);
        if (metrics is null) return null;

        // תוספת, לא הליבה של הכרטיס - כשל כאן לא אמור להפיל את הצגת המדדים
        // העיקריים (שכבר נשלפו בהצלחה למעלה), רק להישאר null ולהתלונן בלוג
        try
        {
            return metrics with { ResourceHealth = await healthReader.GetAvailabilityAsync(_resourceId, ct) };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "לא ניתן היה לקבל Resource Health עבור ה-App Service - ממשיכים בלי זה");
            return metrics;
        }
    }

    // למגמה חודשית: גרנולריות יומית, בלי ResourceHealth (תמיד "עכשיו", לא
    // רלוונטי לעבר). Azure Monitor Metrics שומר מדדים גולמיים 93 יום בלבד
    // (מגבלת פלטפורמה קבועה, לא ניתנת להארכה) - חודש ישן יותר יחזור ריק,
    // וזה מצופה, לא תקלה
    public Task<AppServiceHealthMetricsDto?> GetAppServiceHealthForRangeAsync(DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default) =>
        GetMetricsAsync(new QueryTimeRange(start, end), TimeSpan.FromDays(1), ct);

    private async Task<AppServiceHealthMetricsDto?> GetMetricsAsync(QueryTimeRange timeRange, TimeSpan granularity, CancellationToken ct)
    {
        var averages = await reader.QueryAsync(_resourceId, AverageMetricNames, timeRange, granularity, ct);
        var totals = await reader.QueryAsync(_resourceId, TotalMetricNames, timeRange, granularity, ct, MetricAggregationType.Total);
        if (averages is null || totals is null) return null;

        Dictionary<string, List<MetricPointDto>>? planMetrics = null;
        try
        {
            planMetrics = await reader.QueryAsync(_planResourceId, PlanMetricNames, timeRange, granularity, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "לא ניתן היה לקבל CPU%/Memory%/תור ברמת ה-App Service Plan - ממשיכים בלי זה");
        }

        return new AppServiceHealthMetricsDto(
            CpuTimeSeconds: totals["CpuTime"],
            MemoryWorkingSetBytes: averages["MemoryWorkingSet"],
            Requests: totals["Requests"],
            Http5xx: totals["Http5xx"],
            AverageResponseTimeSeconds: averages["AverageResponseTime"],
            HttpQueueLength: planMetrics?["HttpQueueLength"] ?? [],
            GeneratedAt: DateTimeOffset.UtcNow,
            CpuPercent: planMetrics?["CpuPercentage"],
            MemoryPercent: planMetrics?["MemoryPercentage"]
        );
    }
}
