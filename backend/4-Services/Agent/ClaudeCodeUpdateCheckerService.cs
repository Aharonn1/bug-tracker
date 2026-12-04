using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.DTOs.AiUpdates;
using MyBackendApi.Models.Entities;

namespace MyBackendApi.Services.Agent;

// בודק אם יש שבוע-עדכון חדש בדף "What's New" הרשמי של Claude Code
// (code.claude.com) שעוד לא נראה, ואם כן - מפיק ממנו תקציר-עברית של
// הפריט הכי קריטי/רלוונטי לצוות ושומר לצמיתות (WeekSlug כמפתח). בכוונה
// אין כאן "forceRefresh" שמחייב AI מחדש על שבוע שכבר נראה - בניגוד
// ל-AutoRcaReport/AzureHealthNarrative (שם יש סיבה אמיתית לרצות "תשובה
// טרייה" על אותה תקופה), כאן "השבוע כבר נבדק" פירושו שאין שום דבר חדש
// לסכם, ואין טעם לשלם שוב ל-AI על אותו טקסט בדיוק
public class ClaudeCodeUpdateCheckerService(
    AppDbContext context,
    IConfiguration configuration,
    ILogger<ClaudeCodeUpdateCheckerService> logger,
    IHttpClientFactory httpClientFactory)
{
    private const string WhatsNewUrl = "https://code.claude.com/docs/en/whats-new.md";
    private static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan AiRequestTimeout = TimeSpan.FromSeconds(25);

    private readonly HttpClient _httpClient = httpClientFactory.CreateClient();

    public async Task<ClaudeCodeDigestDto?> GetLatestAsync(CancellationToken ct)
    {
        var latest = await context.ClaudeCodeDigests
            .OrderByDescending(d => d.DetectedAt)
            .FirstOrDefaultAsync(ct);
        return latest is null ? null : ToDto(latest);
    }

    // מזין את טבלת-ההיסטוריה המלאה בעמוד ("כל הפריטים שהוזכרו בכל שבוע
    // שנבדק עד כה") - בניגוד ל-GetLatestAsync שמחזיר רק את השורה האחרונה
    public async Task<IReadOnlyList<ClaudeCodeDigestDto>> GetAllAsync(CancellationToken ct)
    {
        var all = await context.ClaudeCodeDigests
            .OrderByDescending(d => d.DetectedAt)
            .ToListAsync(ct);
        return all.Select(ToDto).ToList();
    }

    public async Task<ClaudeCodeDigestDto?> CheckForUpdatesAsync(CancellationToken ct)
    {
        string markdown;
        using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            timeoutCts.CancelAfter(FetchTimeout);
            try
            {
                markdown = await _httpClient.GetStringAsync(WhatsNewUrl, timeoutCts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "כשל בשליפת דף What's New של Claude Code");
                return await GetLatestAsync(ct);
            }
        }

        var entry = ClaudeCodeDigestParser.ParseLatestEntry(markdown);
        if (entry is null)
        {
            logger.LogWarning("לא ניתן היה לפרש את דף What's New של Claude Code - ייתכן שהפורמט באתר השתנה");
            return await GetLatestAsync(ct);
        }

        var existing = await context.ClaudeCodeDigests.FirstOrDefaultAsync(d => d.WeekSlug == entry.WeekSlug, ct);
        if (existing is not null)
        {
            // כבר ראינו את השבוע הזה - אין משהו חדש לדווח עליו, ואין סיבה
            // לשלם שוב ל-AI על אותו טקסט
            return ToDto(existing);
        }

        var items = await ExtractItemsAsync(entry, ct);

        var digest = new ClaudeCodeDigest
        {
            WeekSlug = entry.WeekSlug,
            DateRangeText = entry.DateRangeText,
            BodyText = entry.BodyText,
            SourceUrl = entry.SourceUrl,
            ItemsJson = JsonSerializer.Serialize(items),
            DetectedAt = DateTime.UtcNow,
        };
        context.ClaudeCodeDigests.Add(digest);
        await context.SaveChangesAsync(ct);

        return ToDto(digest);
    }

    private async Task<List<ClaudeCodeDigestItem>> ExtractItemsAsync(ClaudeCodeDigestEntry entry, CancellationToken ct)
    {
        var apiKey = configuration["AzureOpenAI:ApiKey"];
        var endpoint = configuration["AzureOpenAI:Endpoint"]?.TrimEnd('/');
        var deployment = configuration["AzureOpenAI:DeploymentName"];
        var apiVersion = configuration["AzureOpenAI:ApiVersion"] ?? "2024-06-01";

        var messages = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "system",
                ["content"] = "אתה עוזר שמחלץ לצוות-פיתוח טכני את כל הפריטים/הפיצ'רים שהוזכרו השבוע בכלי הפיתוח " +
                    "Claude Code, מתוך טקסט שסופק - ובודק רלוונטיות ישירה לסטאק הספציפי שלנו לכל פריט, לא המלצה גנרית.\n\n" +
                    "הסטאק שלנו: בקאנד .NET 8/ASP.NET Core + React/TypeScript בפרונט, מתארח ב-Azure " +
                    "(App Service + Azure SQL). יש לנו סוכן-AI אחד משלנו (RcaAgentService) מבוסס Azure OpenAI " +
                    "עם function-calling לשני כלים קריאה-בלבד, תיחום-הזרקה, rate-limiting, usage-logging ו-caching - " +
                    "אבל עדיין בלי RAG, בלי eval-suite אוטומטי, ובלי model-routing. אנחנו גם משתמשים ב-Claude Code " +
                    "עצמו (הכלי שהעדכון מתאר) ככלי-הפיתוח של הצוות - שינוי ב-CLI/hooks/subagents/workflow שלו " +
                    "רלוונטי-פיתוח גם אם הוא לא נוגע ב-runtime AI-engineering.\n\n" +
                    "זהה את כל הפריטים/הפיצ'רים הנפרדים שמוזכרים בטקסט (לרוב יש פריט-כותרת אחד ועוד כמה פריטים " +
                    "ב'Also this week') - לא רק את הכי קריטי. עבור כל פריט, כתוב שורה אחת בפורמט המדויק הבא, בלי שום " +
                    "דבר אחר:\n\n" +
                    "<שם קצר של הפריט> :: <תיאור בעברית במשפט-שניים: מה זה, ובמפורש אם ואיך זה רלוונטי לסטאק שלנו שתואר למעלה - או שלא, ולמה>\n\n" +
                    "חובה: שורה אחת לפריט, בלי מספור, בלי תבליטים (bullets), בלי Markdown, בלי שום טקסט נוסף לפני/אחרי/בין השורות - " +
                    "רק השורות בפורמט הזה, מופרדות בירידת-שורה. בלי להמציא פרטים שלא ניתנו בטקסט."
            },
            new JsonObject
            {
                ["role"] = "user",
                ["content"] = $"{entry.DateRangeText}\n\n{entry.BodyText}"
            }
        };

        var response = await CallAzureOpenAiAsync(endpoint!, deployment!, apiVersion, apiKey!, messages, ct);
        var content = response["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? string.Empty;
        return ParseItems(content);
    }

    private static List<ClaudeCodeDigestItem> ParseItems(string content)
    {
        var items = new List<ClaudeCodeDigestItem>();
        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0) continue;

            var separatorIndex = line.IndexOf("::", StringComparison.Ordinal);
            if (separatorIndex < 0) continue;

            var name = line[..separatorIndex].Trim();
            var description = line[(separatorIndex + 2)..].Trim();
            if (name.Length == 0 || description.Length == 0) continue;

            items.Add(new ClaudeCodeDigestItem(name, description));
        }
        return items;
    }

    private static ClaudeCodeDigestDto ToDto(ClaudeCodeDigest d)
    {
        var items = string.IsNullOrWhiteSpace(d.ItemsJson)
            ? new List<ClaudeCodeDigestItem>()
            : JsonSerializer.Deserialize<List<ClaudeCodeDigestItem>>(d.ItemsJson) ?? new List<ClaudeCodeDigestItem>();

        var itemDtos = items.Select(i => new ClaudeCodeDigestItemDto(i.Name, i.Description)).ToList();
        return new(d.WeekSlug, d.DateRangeText, itemDtos, d.SourceUrl, d.DetectedAt);
    }

    // זהה לעקרון של AzureHealthNarrativeService.CallAzureOpenAiAsync - כפילות
    // מכוונת (ראו ההערות שם) ולא שיתוף, כדי לא לגעת בקוד בדוק/פרוס. זהו כבר
    // השירות הרביעי עם אותו מימוש בדיוק - בדיוק נקודת-המעבר שתועדה שם כ"שווה
    // לשקול חילוץ אמיתי אם זה יצטבר לשירות רביעי"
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
            timeoutCts.CancelAfter(AiRequestTimeout);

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
                    $"הבקשה ל-AI ארכה יותר מ-{AiRequestTimeout.TotalSeconds:0} שניות ובוטלה. נסה שוב.");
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
