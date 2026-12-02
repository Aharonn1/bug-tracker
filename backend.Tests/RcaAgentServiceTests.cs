using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyBackendApi.Exceptions;
using MyBackendApi.Services.Agent;
using MyBackendApi.Services.Plugins;
using Xunit;

namespace MyBackendApi.Tests;

// RcaAgentService קורא בפועל ל-Azure OpenAI ול-raw.githubusercontent.com -
// כאן מוחלף ה-HttpMessageHandler בכפול-בדיקה (ללא ספריית mocking, כמו שאר
// הפרויקט) כדי לבדוק את הלוגיקה (caching/retry/tool-calling/usage) בלי
// לגעת ברשת בפועל
public class RcaAgentServiceTests
{
    // כל בדיקה שולפת תגובה אחת מהתור לכל קריאת HTTP, לפי סדר ההגעה - מספיק
    // כדי לדמות גם רצף "429 ואז 200" (retry) וגם "תשובה-כלים ואז תשובה-סופית"
    private sealed class QueuedHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses;
        public List<HttpRequestMessage> Requests { get; } = [];

        public QueuedHttpMessageHandler(params HttpResponseMessage[] responses)
        {
            _responses = new Queue<HttpResponseMessage>(responses);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (_responses.Count == 0)
            {
                throw new InvalidOperationException("הבדיקה לא ציפתה לעוד קריאת HTTP מעבר למה שהוכן בתור");
            }
            return Task.FromResult(_responses.Dequeue());
        }
    }

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    // ILogger<T> ידני (לא מוק) - רק כדי לתפוס את תוכן הלוגים ולבדוק שרשומת
    // "[AI Usage]" באמת נכתבה, בלי ספריית mocking חיצונית
    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }

    private static IConfiguration BuildConfig() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AzureOpenAI:ApiKey"] = "test-key",
            ["AzureOpenAI:Endpoint"] = "https://fake-openai.test",
            ["AzureOpenAI:DeploymentName"] = "fake-deployment",
        })
        .Build();

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string body)
    {
        var res = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };
        return res;
    }

    private const string DirectAnswerJson = """
        {
          "choices": [ { "message": { "role": "assistant", "content": "ניתוח לדוגמה - אין קשר לקוד ממשלתי" } } ],
          "usage": { "prompt_tokens": 120, "completion_tokens": 40, "total_tokens": 160 }
        }
        """;

    private const string ToolCallJson = """
        {
          "choices": [ { "message": { "role": "assistant", "content": null, "tool_calls": [
            { "id": "call_1", "type": "function", "function": { "name": "check_gateway_latency", "arguments": "{\"targetGateway\":\"Tehila\"}" } }
          ] } } ],
          "usage": { "prompt_tokens": 200, "completion_tokens": 30, "total_tokens": 230 }
        }
        """;

    private const string FinalAfterToolJson = """
        {
          "choices": [ { "message": { "role": "assistant", "content": "דו\"ח סופי אחרי הפעלת כלי" } } ],
          "usage": { "prompt_tokens": 250, "completion_tokens": 60, "total_tokens": 310 }
        }
        """;

    private const string ResolvedAnswerJson = """
        {
          "choices": [ { "message": { "role": "assistant", "content": "ניתוח אחרי שהתקרית נפתרה" } } ],
          "usage": { "prompt_tokens": 90, "completion_tokens": 20, "total_tokens": 110 }
        }
        """;

    private static (RcaAgentService service, QueuedHttpMessageHandler handler, CapturingLogger<RcaAgentService> logger, IMemoryCache cache)
        CreateService(params HttpResponseMessage[] responses)
    {
        var handler = new QueuedHttpMessageHandler(responses);
        var httpClient = new HttpClient(handler);
        var factory = new StubHttpClientFactory(httpClient);
        var plugins = new DiagnosticPlugins(NullLogger<DiagnosticPlugins>.Instance, BuildConfig());
        var cache = new MemoryCache(new MemoryCacheOptions());
        var logger = new CapturingLogger<RcaAgentService>();

        var service = new RcaAgentService(BuildConfig(), logger, plugins, factory, cache);
        return (service, handler, logger, cache);
    }

    // עוטף את ה-17 פרמטרים עם ברירות-מחדל סבירות, כך שכל בדיקה משנה רק מה שרלוונטי לה
    private static Task<string> Analyze(
        RcaAgentService service,
        long incidentId = 1,
        bool isResolved = false,
        string? resolutionNotes = null,
        int occurrencesCount = 1,
        DateTime? lastSeenAt = null) =>
        service.AnalyzeAndRemediateIncidentAsync(
            incidentId,
            errorCode: "CLIENT_JS_CRASH",
            errorMessage: "Failed to fetch",
            category: "General",
            subsystem: "WebClient",
            hebrewDescription: "שגיאת רשת בצד הלקוח",
            caseNumber: null,
            playbook: null,
            stackTrace: null,
            codeLocationFilePath: null,
            codeLocationLine: null,
            codeLocationRef: "main",
            activeAzureServiceHealthSummary: null,
            deployContextSummary: null,
            isResolved: isResolved,
            resolutionNotes: resolutionNotes,
            occurrencesCount: occurrencesCount,
            lastSeenAt: lastSeenAt ?? new DateTime(2026, 1, 1));

    [Fact]
    public async Task NoToolCalls_ReturnsContentDirectly_AndLogsUsage()
    {
        var (service, handler, logger, _) = CreateService(JsonResponse(HttpStatusCode.OK, DirectAnswerJson));

        var result = await Analyze(service);

        Assert.Equal("ניתוח לדוגמה - אין קשר לקוד ממשלתי", result);
        Assert.Single(handler.Requests);
        Assert.Contains(logger.Messages, m => m.Contains("[AI Usage]") && m.Contains("160"));
    }

    [Fact]
    public async Task ToolCalls_InvokesPluginAndReturnsFinalContent()
    {
        var (service, handler, logger, _) = CreateService(
            JsonResponse(HttpStatusCode.OK, ToolCallJson),
            JsonResponse(HttpStatusCode.OK, FinalAfterToolJson));

        var result = await Analyze(service);

        Assert.Equal("דו\"ח סופי אחרי הפעלת כלי", result);
        Assert.Equal(2, handler.Requests.Count);
        // לוג usage נכתב גם לקריאה הראשונה (עם ה-tool_calls) וגם לסופית
        Assert.Contains(logger.Messages, m => m.Contains("ראשונה") && m.Contains("230"));
        Assert.Contains(logger.Messages, m => m.Contains("סופית") && m.Contains("310"));
    }

    [Fact]
    public async Task TransientServerError_RetriesOnceThenSucceeds()
    {
        var throttled = JsonResponse(HttpStatusCode.TooManyRequests, "{}");
        throttled.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);

        var (service, handler, _, _) = CreateService(throttled, JsonResponse(HttpStatusCode.OK, DirectAnswerJson));

        var result = await Analyze(service);

        Assert.Equal("ניתוח לדוגמה - אין קשר לקוד ממשלתי", result);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task PersistentServerError_ThrowsAiServiceUnavailable_AfterOneRetry()
    {
        var throttled1 = JsonResponse(HttpStatusCode.TooManyRequests, "{}");
        throttled1.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
        var throttled2 = JsonResponse(HttpStatusCode.TooManyRequests, "{}");

        var (service, handler, _, _) = CreateService(throttled1, throttled2);

        await Assert.ThrowsAsync<AiServiceUnavailableException>(() => Analyze(service));
        // בדיוק 2 ניסיונות (1 מקורי + 1 חוזר) - לא עוד ועוד
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task SameIncidentState_SecondCallServedFromCache_NoAdditionalHttpCall()
    {
        var (service, handler, logger, _) = CreateService(JsonResponse(HttpStatusCode.OK, DirectAnswerJson));

        var first = await Analyze(service, incidentId: 42, occurrencesCount: 3);
        var second = await Analyze(service, incidentId: 42, occurrencesCount: 3);

        Assert.Equal(first, second);
        // רק קריאת HTTP אחת בסך הכול - השנייה הוחזרה מהמטמון
        Assert.Single(handler.Requests);
        Assert.Contains(logger.Messages, m => m.Contains("[AI Cache]"));
    }

    [Fact]
    public async Task IncidentStateChanged_BypassesCache_MakesNewHttpCall()
    {
        var (service, handler, _, _) = CreateService(
            JsonResponse(HttpStatusCode.OK, DirectAnswerJson),
            JsonResponse(HttpStatusCode.OK, ResolvedAnswerJson));

        await Analyze(service, incidentId: 7, isResolved: false, occurrencesCount: 1);
        // אותה תקרית, אבל עכשיו מסומנת כפתורה - חייבת לדלג על המטמון, לא
        // להחזיר את הניתוח הישן מלפני שהתקרית נפתרה
        var second = await Analyze(service, incidentId: 7, isResolved: true, resolutionNotes: "הופעלה מחדש", occurrencesCount: 1);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("נפתרה", second);
    }
}
