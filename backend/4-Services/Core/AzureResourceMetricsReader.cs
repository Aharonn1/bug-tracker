using Azure.Identity;
using Azure.Monitor.Query;
using Azure.Monitor.Query.Models;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.DTOs.Telemetry;

namespace MyBackendApi.Services.Core;

// עוטף את ה-Service Principal המשותף (Monitoring:TenantId/ClientId/ClientSecret)
// וקריאה גנרית למדדי פלטפורמה של כל משאב Azure - משותף בין AzureSqlMetricsService
// ו-AzureAppServiceMetricsService כדי לא לכפול את לוגיקת ההתחברות וה-credential
public class AzureResourceMetricsReader
{
    // כל נקודה בגרפים של 24 השעות מייצגת 5 דקות
    public static readonly TimeSpan LiveGranularity = TimeSpan.FromMinutes(5);

    private readonly MetricsQueryClient? _client;
    private readonly ILogger<AzureResourceMetricsReader> _logger;

    public AzureResourceMetricsReader(IConfiguration configuration, ILogger<AzureResourceMetricsReader> logger)
    {
        _logger = logger;

        var tenantId = configuration["Monitoring:TenantId"];
        var clientId = configuration["Monitoring:ClientId"];
        var clientSecret = configuration["Monitoring:ClientSecret"];

        if (!string.IsNullOrEmpty(tenantId) && !string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(clientSecret))
        {
            var credential = new ClientSecretCredential(tenantId, clientId, clientSecret);
            _client = new MetricsQueryClient(credential);
        }
    }

    public Task<Dictionary<string, List<MetricPointDto>>?> QueryAsync(
        string? resourceId,
        IReadOnlyList<string> metricNames,
        TimeSpan window,
        CancellationToken ct = default) =>
        QueryAsync(resourceId, metricNames, new QueryTimeRange(window), LiveGranularity, ct);

    // גרסה עם טווח/גרנולריות מפורשים - משמשת למגמה חודשית (DateTimeOffset
    // קבוע, לא "X שעות אחורה מעכשיו"), עם גרנולריות יומית כדי לא להחזיר
    // אלפי נקודות לחודש שלם. אותה לוגיקה בדיוק מתחתיה - רק המקור לטווח שונה
    public async Task<Dictionary<string, List<MetricPointDto>>?> QueryAsync(
        string? resourceId,
        IReadOnlyList<string> metricNames,
        QueryTimeRange timeRange,
        TimeSpan granularity,
        CancellationToken ct = default,
        // מדדים שסופרים (בקשות, שגיאות, שניות מעבד) חייבים Total. Average שלהם הוא
        // הסכום חלקי מספר הדגימות, ולכן "בקשות" נראה כ-1 גם כשהיו מאות
        MetricAggregationType? aggregation = null)
    {
        var aggregationType = aggregation ?? MetricAggregationType.Average;
        if (_client is null || string.IsNullOrEmpty(resourceId))
        {
            _logger.LogWarning("Azure Monitor לא מוגדר - חסרים פרטי התחברות (Monitoring:TenantId/ClientId/ClientSecret) או מזהה משאב");
            return null;
        }

        var options = new MetricsQueryOptions
        {
            TimeRange = timeRange,
            Granularity = granularity,
        };
        options.Aggregations.Add(aggregationType);

        try
        {
            var response = await _client.QueryResourceAsync(resourceId, metricNames, options, ct);
            return Extract(response.Value.Metrics, metricNames, aggregationType);
        }
        catch (Exception ex)
        {
            // Azure Monitor פוסל את כל הבקשה אם אפילו שם מדד אחד מתוך הרשימה
            // לא נתמך למשאב הזה (למשל מדד שקיים ל-App Service על Windows אבל
            // לא על Linux) - אז נופלים חזרה לשאילתה נפרדת לכל מדד בנפרד, כדי
            // שמדד תקין אחד לא ימנע מכל השאר להישלף
            _logger.LogWarning(ex, "שאילתת Azure Monitor מרוכזת נכשלה עבור {ResourceId} - נופל לשאילתות נפרדות לכל מדד", resourceId);

            var result = new Dictionary<string, List<MetricPointDto>>();
            Exception? lastFailure = null;
            var anySucceeded = false;

            foreach (var metricName in metricNames)
            {
                try
                {
                    var single = await _client.QueryResourceAsync(resourceId, [metricName], options, ct);
                    var extracted = Extract(single.Value.Metrics, [metricName], aggregationType);
                    result[metricName] = extracted[metricName];
                    anySucceeded = true;
                }
                catch (Exception singleEx)
                {
                    _logger.LogError(singleEx, "מדד {MetricName} נכשל עבור {ResourceId}", metricName, resourceId);
                    result[metricName] = [];
                    lastFailure = singleEx;
                }
            }

            // אם אף מדד אחד לא הצליח, זו לא "עדיין אין נתונים" - זו כנראה
            // תקלת הרשאות/credential אמיתית. זורקים כדי שהתשובה תהיה 500
            // ברור (GlobalExceptionHandler) במקום 200 עם מערכים ריקים שנראה
            // זהה לחלוטין ל"אין מספיק נתונים להצגת מגמה" בפרונטנד - בדיוק
            // מה שהסתיר תקלת הרשאות אמיתית במשך ימים
            if (!anySucceeded && lastFailure is not null)
            {
                throw new AzureMonitorQueryFailedException(resourceId, lastFailure);
            }

            return result;
        }
    }

    public static Dictionary<string, List<MetricPointDto>> Extract(
        IReadOnlyList<MetricResult> metrics, IReadOnlyList<string> metricNames, MetricAggregationType aggregation)
    {
        var result = new Dictionary<string, List<MetricPointDto>>();
        foreach (var metricName in metricNames)
        {
            var metric = metrics.FirstOrDefault(m => m.Name == metricName);
            result[metricName] = metric is null
                ? []
                : metric.TimeSeries
                    .SelectMany(ts => ts.Values)
                    .Select(v => new MetricPointDto(v.TimeStamp, aggregation == MetricAggregationType.Total ? v.Total : v.Average))
                    .OrderBy(p => p.Timestamp)
                    .ToList();
        }
        return result;
    }
}
