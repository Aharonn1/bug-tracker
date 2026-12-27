using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyBackendApi.Data;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.DTOs.Telemetry;
using MyBackendApi.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace MyBackendApi.Services.Agent;

// הסבר AI על מגמת בריאות Azure החודשית - שירות נפרד לגמרי מ-RcaAgentService
// בכוונה, לא הרחבה שלו: אין כאן tools, אין השוואת-קוד, קריאה חד-פעמית
// "הנה מספרים, תסביר". נפרד גם כדי לא לגעת בקוד בדוק ופרוס (RcaAgentService)
// רק כדי לשתף כמה שורות קריאת-HTTP - סיכון מיותר מול תועלת-DRY קטנה.
// אותו עיקרון בדיוק של "נחקר פעם, נשמר לצמיתות" כמו AutoRcaReport על תקרית
public class AzureHealthNarrativeService(
    AppDbContext context,
    IConfiguration configuration,
    ILogger<AzureHealthNarrativeService> logger,
    IHttpClientFactory httpClientFactory)
{
    private readonly HttpClient _httpClient = httpClientFactory.CreateClient();
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(25);

    public async Task<AzureHealthNarrativeDto> GetOrGenerateAsync(
        int year,
        int month,
        AzureHealthMonthlyDto data,
        bool forceRefresh,
        CancellationToken ct = default)
    {
        if (!forceRefresh)
        {
            var existing = await context.AzureHealthNarratives
                .FirstOrDefaultAsync(n => n.Year == year && n.Month == month, ct);
            if (existing is not null && IsStillValid(existing.GeneratedAt, year, month, DateTime.UtcNow))
            {
                logger.LogInformation("[AI Cache] הסבר חודשי הוחזר מה-DB עבור {Year}-{Month} - בלי קריאה חדשה ל-AI", year, month);
                return new AzureHealthNarrativeDto(existing.Narrative, existing.GeneratedAt);
            }
        }

        var summary = BuildSummaryText(data, year, month);

        var apiKey = configuration["AzureOpenAI:ApiKey"];
        var endpoint = configuration["AzureOpenAI:Endpoint"]?.TrimEnd('/');
        var deployment = configuration["AzureOpenAI:DeploymentName"];
        var apiVersion = configuration["AzureOpenAI:ApiVersion"] ?? "2024-06-01";

        var messages = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "system",
                ["content"] = "אתה עוזר תפעולי (NOC) שמסביר בעברית פשוטה, לצוות טכני, מה קרה בתשתית " +
                    "Azure של מערכת ניטור-תקלות משפטית, על בסיס מספרים שכבר חושבו מראש (ממוצע/מקסימום/מינימום " +
                    "וספירות). אל תמציא מספרים שלא ניתנו לך, ואל תנחש סיבות-שורש ספציפיות שאין להן בסיס " +
                    "בנתונים - רק תאר מגמות ותן דגשים (למשל: אם מדד קרוב לסף התרעה, או אם יש הרבה כשלים " +
                    "מסוג מסוים). פסקה או שתיים, לא דו\"ח ארוך. אל תציע פעולות-תיקון קונקרטיות - זה מחוץ לתפקיד שלך כאן, רק תיאור ומסקנות."
            },
            new JsonObject
            {
                ["role"] = "user",
                ["content"] = summary
            }
        };

        var firstResponse = await CallAzureOpenAiAsync(endpoint!, deployment!, apiVersion, apiKey!, messages, ct);
        LogAiUsage(year, month, firstResponse);

        var narrative = firstResponse["choices"]?[0]?["message"]?["content"]?.GetValue<string>()
            ?? "לא התקבלה תשובה מהמודל.";
        var generatedAt = DateTimeOffset.UtcNow;

        var row = await context.AzureHealthNarratives.FirstOrDefaultAsync(n => n.Year == year && n.Month == month, ct);
        if (row is null)
        {
            row = new AzureHealthNarrative { Year = year, Month = month };
            context.AzureHealthNarratives.Add(row);
        }
        row.Narrative = narrative;
        row.GeneratedAt = generatedAt.UtcDateTime;
        await context.SaveChangesAsync(ct);

        return new AzureHealthNarrativeDto(narrative, generatedAt);
    }

    // הסבר שנכתב באמצע החודש לא מתאר את כל החודש. אחרי שהחודש נגמר הוא נכתב פעם
    // אחת ונשמר לתמיד, ועד אז הוא תקף ליממה
    public static bool IsStillValid(DateTime generatedAt, int year, int month, DateTime now)
    {
        var monthEnd = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);
        return generatedAt >= monthEnd || (now < monthEnd && now - generatedAt < TimeSpan.FromHours(24));
    }

    private static string BuildSummaryText(AzureHealthMonthlyDto data, int year, int month)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"נתוני בריאות Azure עבור {year}-{month:D2}:");
        sb.AppendLine();

        sb.AppendLine("--- התרעות ---");
        sb.AppendLine($"סה\"כ התרעות בחודש: {data.Occurrences.TotalOccurrences}");
        if (data.Occurrences.ByAlertType.Count > 0)
        {
            foreach (var byType in data.Occurrences.ByAlertType)
            {
                sb.AppendLine($"  {byType.AlertType}: {byType.Count} פעמים");
            }
        }

        if (data.AppServiceMetrics is { } app)
        {
            sb.AppendLine();
            sb.AppendLine("--- App Service (שרת ה-API) ---");
            sb.AppendLine(MetricSummaryText.DescribeMetric("CPU", app.CpuPercent, "%"));
            sb.AppendLine(MetricSummaryText.DescribeMetric("זיכרון", app.MemoryPercent, "%"));
            sb.AppendLine(MetricSummaryText.DescribeMetric("זמן תגובה ממוצע", app.AverageResponseTimeSeconds, " שניות"));
            sb.AppendLine(MetricSummaryText.DescribeMetric("אורך תור HTTP", app.HttpQueueLength, ""));
            var total5xx = app.Http5xx.Where(p => p.Value.HasValue).Sum(p => p.Value!.Value);
            sb.AppendLine($"סה\"כ שגיאות 5xx בחודש: {total5xx:0}");
            if (app.ResourceHealth is { } rh)
            {
                sb.AppendLine($"סטטוס Resource Health: {rh.AvailabilityState}{(rh.Summary is null ? "" : $" - {rh.Summary}")}");
            }
        }
        else
        {
            sb.AppendLine();
            sb.AppendLine("--- App Service: אין נתונים זמינים לחודש זה (מעבר למגבלת השמירה של Azure) ---");
        }

        if (data.SqlMetrics is { } sql)
        {
            sb.AppendLine();
            sb.AppendLine("--- Azure SQL ---");
            sb.AppendLine(MetricSummaryText.DescribeMetric("DTU", sql.DtuPercent, "%"));
            sb.AppendLine(MetricSummaryText.DescribeMetric("Workers", sql.WorkersPercent, "%"));
            sb.AppendLine(MetricSummaryText.DescribeMetric("Sessions", sql.SessionsPercent, "%"));
            if (sql.DiagnosticSummary is { } diag)
            {
                sb.AppendLine($"Deadlocks: {diag.DeadlocksCount}, Blocks: {diag.BlocksCount}, Errors: {diag.ErrorsCount}, Timeouts: {diag.TimeoutsCount}");
            }
            if (sql.ResourceHealth is { } rh)
            {
                sb.AppendLine($"סטטוס Resource Health: {rh.AvailabilityState}{(rh.Summary is null ? "" : $" - {rh.Summary}")}");
            }
        }
        else
        {
            sb.AppendLine();
            sb.AppendLine("--- Azure SQL: אין נתונים זמינים לחודש זה (מעבר למגבלת השמירה של Azure) ---");
        }

        return sb.ToString();
    }

    private void LogAiUsage(int year, int month, JsonObject response)
    {
        var usage = response["usage"];
        if (usage is null) return;

        var promptTokens = usage["prompt_tokens"]?.GetValue<int>() ?? 0;
        var completionTokens = usage["completion_tokens"]?.GetValue<int>() ?? 0;
        var totalTokens = usage["total_tokens"]?.GetValue<int>() ?? 0;

        logger.LogInformation(
            "[AI Usage] הסבר חודשי {Year}-{Month}: {PromptTokens} טוקני-קלט + {CompletionTokens} טוקני-פלט = {TotalTokens} סה״כ",
            year, month, promptTokens, completionTokens, totalTokens);
    }

    // אותו עיקרון בדיוק כמו RcaAgentService.CallAzureOpenAiAsync (ניסיון +
    // ניסיון-חוזר בודד על 429/5xx) - מומש כאן בנפרד ולא משותף, כדי לא לגעת
    // בקוד הבדוק/הפרוס של RcaAgentService בשביל שיתוף קטן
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
