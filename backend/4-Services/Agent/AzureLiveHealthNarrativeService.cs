using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.DTOs.Telemetry;

namespace MyBackendApi.Services.Agent;

// הסבר AI על חלון "24 שעות אחרונות" החי (App Service / Azure SQL) - בניגוד
// ל-AzureHealthNarrativeService (חודש קבוע בעבר, נשמר ב-DB לתמיד), כאן
// החלון עצמו נע כל הזמן, אז "לשמור לתמיד" לא נכון - משתמשים ב-IMemoryCache
// עם TTL קצר (10 דקות) בדיוק כמו RcaAgentService, כדי שהסבר "חי" לא יוצג
// כעדכני כששעות עברו מאז שנוצר
public class AzureLiveHealthNarrativeService(
    IConfiguration configuration,
    ILogger<AzureLiveHealthNarrativeService> logger,
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache)
{
    private readonly HttpClient _httpClient = httpClientFactory.CreateClient();
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    public Task<AzureHealthNarrativeDto> SummarizeAppServiceAsync(AppServiceHealthMetricsDto data, bool forceRefresh, CancellationToken ct = default)
    {
        var summary = new StringBuilder()
            .AppendLine("נתוני בריאות App Service (הבקאנד) - 24 השעות האחרונות:")
            .AppendLine(MetricSummaryText.DescribeMetric("CPU", data.CpuPercent, "%"))
            .AppendLine(MetricSummaryText.DescribeMetric("זיכרון", data.MemoryPercent, "%"))
            .AppendLine(MetricSummaryText.DescribeMetric("זמן תגובה ממוצע", data.AverageResponseTimeSeconds, " שניות"))
            .AppendLine(MetricSummaryText.DescribeMetric("אורך תור HTTP", data.HttpQueueLength, ""))
            .AppendLine(MetricSummaryText.DescribeMetric("בקשות (Requests)", data.Requests, ""))
            .AppendLine(MetricSummaryText.DescribeMetric("שגיאות 5xx", data.Http5xx, ""))
            .AppendLine(data.ResourceHealth is { } rh
                ? $"סטטוס Resource Health: {rh.AvailabilityState}{(rh.Summary is null ? "" : $" - {rh.Summary}")}"
                : "Resource Health: לא זמין")
            .ToString();

        return GetOrGenerateAsync("app-service", summary, forceRefresh, ct);
    }

    public Task<AzureHealthNarrativeDto> SummarizeSqlAsync(SqlHealthMetricsDto data, bool forceRefresh, CancellationToken ct = default)
    {
        var summary = new StringBuilder()
            .AppendLine("נתוני בריאות Azure SQL - 24 השעות האחרונות:")
            .AppendLine(MetricSummaryText.DescribeMetric("DTU", data.DtuPercent, "%"))
            .AppendLine(MetricSummaryText.DescribeMetric("Workers", data.WorkersPercent, "%"))
            .AppendLine(MetricSummaryText.DescribeMetric("Sessions", data.SessionsPercent, "%"))
            .AppendLine(data.DiagnosticSummary is { } diag
                ? $"Deadlocks: {diag.DeadlocksCount}, Blocks: {diag.BlocksCount}, Errors: {diag.ErrorsCount}, Timeouts: {diag.TimeoutsCount}"
                : "אין נתוני Deadlocks/Blocks/Errors/Timeouts זמינים")
            .AppendLine(data.ResourceHealth is { } rh
                ? $"סטטוס Resource Health: {rh.AvailabilityState}{(rh.Summary is null ? "" : $" - {rh.Summary}")}"
                : "Resource Health: לא זמין")
            .ToString();

        return GetOrGenerateAsync("sql", summary, forceRefresh, ct);
    }

    private async Task<AzureHealthNarrativeDto> GetOrGenerateAsync(string resourceKey, string summary, bool forceRefresh, CancellationToken ct)
    {
        var cacheKey = $"live-health-narrative:{resourceKey}";
        if (!forceRefresh && cache.TryGetValue(cacheKey, out AzureHealthNarrativeDto? cached) && cached is not null)
        {
            logger.LogInformation("[AI Cache] הסבר חי הוחזר מהמטמון עבור {ResourceKey} - בלי קריאה חדשה ל-AI", resourceKey);
            return cached;
        }

        var apiKey = configuration["AzureOpenAI:ApiKey"];
        var endpoint = configuration["AzureOpenAI:Endpoint"]?.TrimEnd('/');
        var deployment = configuration["AzureOpenAI:DeploymentName"];
        var apiVersion = configuration["AzureOpenAI:ApiVersion"] ?? "2024-06-01";

        var messages = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "system",
                ["content"] = "אתה עוזר תפעולי (NOC) שמסביר בעברית פשוטה, לצוות טכני, מה המצב הנוכחי בתשתית " +
                    "Azure של מערכת ניטור-תקלות משפטית, על בסיס מספרים שכבר חושבו מראש (ממוצע/מקסימום וספירות) " +
                    "מ-24 השעות האחרונות. אל תמציא מספרים שלא ניתנו לך. פסקה קצרה אחת, לא דו\"ח ארוך - זה " +
                    "חלון חי, לא סיכום היסטורי. אל תציע פעולות-תיקון קונקרטיות, רק תאר את המצב ודגשים אם יש."
            },
            new JsonObject
            {
                ["role"] = "user",
                ["content"] = summary
            }
        };

        var response = await CallAzureOpenAiAsync(endpoint!, deployment!, apiVersion, apiKey!, messages, ct);
        LogAiUsage(resourceKey, response);

        var narrative = response["choices"]?[0]?["message"]?["content"]?.GetValue<string>()
            ?? "לא התקבלה תשובה מהמודל.";
        var result = new AzureHealthNarrativeDto(narrative, DateTimeOffset.UtcNow);

        cache.Set(cacheKey, result, CacheDuration);
        return result;
    }

    private void LogAiUsage(string resourceKey, JsonObject response)
    {
        var usage = response["usage"];
        if (usage is null) return;

        var promptTokens = usage["prompt_tokens"]?.GetValue<int>() ?? 0;
        var completionTokens = usage["completion_tokens"]?.GetValue<int>() ?? 0;
        var totalTokens = usage["total_tokens"]?.GetValue<int>() ?? 0;

        logger.LogInformation(
            "[AI Usage] הסבר חי {ResourceKey}: {PromptTokens} טוקני-קלט + {CompletionTokens} טוקני-פלט = {TotalTokens} סה״כ",
            resourceKey, promptTokens, completionTokens, totalTokens);
    }

    // זהה ל-CallAzureOpenAiAsync של AzureHealthNarrativeService - כפילות
    // מכוונת (ראו ההערה שם) ולא שיתוף, כדי לא לגעת בקוד בדוק/פרוס בשביל
    // DRY קטן. אם זה יצטבר לשירות רביעי, שווה לשקול חילוץ אמיתי אז
    private async Task<JsonObject> CallAzureOpenAiAsync(
        string endpoint, string deployment, string apiVersion, string apiKey, JsonArray messages, CancellationToken ct)
    {
        var payload = new JsonObject
        {
            ["messages"] = messages.DeepClone(),
            ["temperature"] = 0.2
        };

        var requestUri = $"{endpoint}/openai/deployments/{deployment}/chat/completions?api-version={apiVersion}";

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(RequestTimeout);

            using var req = new HttpRequestMessage(HttpMethod.Post, requestUri)
            {
                Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("api-key", apiKey);

            HttpResponseMessage res;
            try
            {
                res = await _httpClient.SendAsync(req, timeoutCts.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new AiServiceUnavailableException(
                    $"הבקשה ל-AI ארכה יותר מ-{RequestTimeout.TotalSeconds:0} שניות ובוטלה. נסה שוב.");
            }

            using (res)
            {
                if (res.IsSuccessStatusCode)
                {
                    var jsonStr = await res.Content.ReadAsStringAsync(ct);
                    return JsonNode.Parse(jsonStr)!.AsObject();
                }

                var isRetryable = res.StatusCode == System.Net.HttpStatusCode.TooManyRequests || (int)res.StatusCode >= 500;
                if (isRetryable && attempt == 1)
                {
                    var retryAfter = res.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
                    await Task.Delay(retryAfter, ct);
                    continue;
                }

                var errorBody = await res.Content.ReadAsStringAsync(ct);
                throw res.StatusCode switch
                {
                    System.Net.HttpStatusCode.TooManyRequests => new AiServiceUnavailableException(
                        "שירות ה-AI עמוס כרגע. מומלץ לנסות שוב בעוד דקה."),
                    System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden => new AiServiceUnavailableException(
                        "תקלת הרשאות מול ספק ה-AI."),
                    var code when (int)code >= 500 => new AiServiceUnavailableException(
                        "שירות ה-AI החיצוני אינו זמין כרגע."),
                    // ראו ההערה המקבילה ב-RcaAgentService - Content Filter המובנה של
                    // Azure OpenAI חוסם 400 לפני שהמודל רץ בכלל, במקום לשפוך JSON גולמי
                    System.Net.HttpStatusCode.BadRequest when errorBody.Contains("content_filter") =>
                        new AiServiceUnavailableException(
                            "הבקשה נחסמה אוטומטית על ידי מנגנון-הסינון המובנה של ספק ה-AI. זו הגנה שפעלה כמתוכנן, לא תקלה במערכת."),
                    _ => new InvalidOperationException($"Azure OpenAI Error ({res.StatusCode}): {errorBody}")
                };
            }
        }

        throw new AiServiceUnavailableException("שירות ה-AI החיצוני אינו זמין כרגע.");
    }
}
