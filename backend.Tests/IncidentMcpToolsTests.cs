using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using MyBackendApi.Data;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Mcp;
using MyBackendApi.Services.Tenancy;
using Xunit;

namespace MyBackendApi.Tests;

// בודק את IncidentMcpTools מול DbContext אמיתי (EF Core InMemory, לא מדומה)
// עם ה-Global Query Filter של ה-Tenant פעיל בפועל - זו הדרך היחידה לבדוק
// באמת את ההנחה המרכזית של שלב 1 ב-MCP: שבידוד-לקוחות "מגיע בחינם" מאותו
// Global Query Filter שכל שאר ה-API הזה כבר נשען עליו, בלי שום קוד בידוד
// ייעודי בתוך הכלים עצמם. לא בודק את שכבת ה-Transport/Protocol של ה-MCP
// SDK עצמה (זה תפקיד ה-SDK) - רק את הלוגיקה של הכלים: השאילתות, הבידוד,
// וכתיבת שורת-הביקורת
public class IncidentMcpToolsTests
{
    private sealed class FakeTenantProvider(string tenantId) : ICurrentTenantProvider
    {
        public string TenantId { get; set; } = tenantId;
    }

    private sealed class FakeUserProvider(int? userId = 1) : ICurrentUserProvider
    {
        public int? UserId { get; } = userId;
        public bool IsAdmin => false;
        public bool IsSiteAdmin => false;
        public bool IsAdminOrAbove => false;
    }

    // כל בדיקה מקבלת שם מסד-נתונים-בזיכרון ייחודי משלה (Guid) - כך שכמה
    // בדיקות יכולות לרוץ במקביל בלי להתנגש על אותם נתונים, אבל כמה "קונטקסטים"
    // (שמדמים כמה בקשות HTTP שונות, כל אחת עם Tenant נוכחי משלה) יכולים
    // לחלוק את אותו מסד-נתונים-בזיכרון בתוך בדיקה אחת
    private static AppDbContext CreateContext(string dbName, ICurrentTenantProvider tenantProvider, ICurrentUserProvider userProvider)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new AppDbContext(options, tenantProvider, userProvider);
    }

    // מעביר בפירוש את ה-tenantProvider/userProvider הנכונים ל-McpAuditLogger
    // (אותם provider-ים בדיוק ששימשו לבנות את ה-context) - כך ששורת הביקורת
    // שנכתבת משתמשת ב-TenantId הנוכחי האמיתי, לא בפלייסהולדר
    private static IncidentMcpTools CreateTools(AppDbContext context, ICurrentTenantProvider tenantProvider, ICurrentUserProvider userProvider)
    {
        var cache = new ErrorCatalogCacheService(context, new MemoryCache(new MemoryCacheOptions()));
        var auditLogger = new McpAuditLogger(context, tenantProvider, userProvider, NullLogger<McpAuditLogger>.Instance);
        return new IncidentMcpTools(context, cache, auditLogger);
    }

    private static SystemErrorIncident BuildIncident(
        string tenantId,
        string caseNumber,
        string errorCode = "ERR_GENERIC",
        bool isResolved = false,
        DateTime? createdAt = null)
    {
        var created = createdAt ?? DateTime.UtcNow;
        return new SystemErrorIncident
        {
            TenantId = tenantId,
            ErrorFingerprintHash = $"fp-{tenantId}-{caseNumber}",
            ErrorCode = errorCode,
            ErrorMessage = $"Error message for {caseNumber}",
            CaseNumber = caseNumber,
            Status = isResolved ? IncidentStatus.Closed : IncidentStatus.New,
            IsResolved = isResolved,
            CreatedAt = created,
            LastSeenAt = created,
            ResolvedAt = isResolved ? created : null,
        };
    }

    // == בדיקת בידוד-הלקוחות המרכזית (get_incident_by_case_number) ==

    [Fact]
    public async Task GetIncidentByCaseNumber_SameCaseNumberDifferentTenants_EachTenantOnlySeesItsOwn()
    {
        var dbName = Guid.NewGuid().ToString();

        // זורעים את שני הלקוחות דרך קונטקסט שלישי, עצמאי - ה-Global Query
        // Filter חל רק על שאילתות קריאה (SELECT), לא על כתיבה, אז זה בטוח
        // גם אם ה-TenantId "הנוכחי" של קונטקסט הזריעה לא תואם לנתון שנכתב
        using (var seedContext = CreateContext(dbName, new FakeTenantProvider("irrelevant-for-writes"), new FakeUserProvider()))
        {
            seedContext.SystemErrorIncidents.Add(BuildIncident("tenant-a", "SAME-CASE", errorCode: "ERR_TENANT_A"));
            seedContext.SystemErrorIncidents.Add(BuildIncident("tenant-b", "SAME-CASE", errorCode: "ERR_TENANT_B"));
            await seedContext.SaveChangesAsync();
        }

        var tenantAProvider = new FakeTenantProvider("tenant-a");
        using var contextA = CreateContext(dbName, tenantAProvider, new FakeUserProvider());
        var toolsA = CreateTools(contextA, tenantAProvider, new FakeUserProvider());

        var tenantBProvider = new FakeTenantProvider("tenant-b");
        using var contextB = CreateContext(dbName, tenantBProvider, new FakeUserProvider());
        var toolsB = CreateTools(contextB, tenantBProvider, new FakeUserProvider());

        var resultFromTenantA = await toolsA.GetIncidentByCaseNumber("SAME-CASE", CancellationToken.None);
        var resultFromTenantB = await toolsB.GetIncidentByCaseNumber("SAME-CASE", CancellationToken.None);

        // כל לקוח חייב לראות רק את התקרית *שלו*, גם כששני הלקוחות משתמשים
        // באותו מספר תיק בדיוק - זו הדרישה הקריטית: אסור בשום אופן שתקרית
        // של tenant-b תהיה נגישה דרך תקרית ב-tenant-a ולהיפך
        Assert.Contains("ERR_TENANT_A", resultFromTenantA);
        Assert.DoesNotContain("ERR_TENANT_B", resultFromTenantA);

        Assert.Contains("ERR_TENANT_B", resultFromTenantB);
        Assert.DoesNotContain("ERR_TENANT_A", resultFromTenantB);
    }

    [Fact]
    public async Task GetIncidentByCaseNumber_CaseNumberBelongsToOtherTenant_ReturnsNotFound_DoesNotLeakExistence()
    {
        var dbName = Guid.NewGuid().ToString();

        using (var seedContext = CreateContext(dbName, new FakeTenantProvider("irrelevant-for-writes"), new FakeUserProvider()))
        {
            seedContext.SystemErrorIncidents.Add(BuildIncident("tenant-b", "ONLY-IN-B", errorCode: "ERR_TENANT_B"));
            await seedContext.SaveChangesAsync();
        }

        var tenantAProvider = new FakeTenantProvider("tenant-a");
        using var contextA = CreateContext(dbName, tenantAProvider, new FakeUserProvider());
        var toolsA = CreateTools(contextA, tenantAProvider, new FakeUserProvider());

        var result = await toolsA.GetIncidentByCaseNumber("ONLY-IN-B", CancellationToken.None);

        // "לא נמצא" רגיל - בדיוק כמו מספר תיק שלא קיים בכלל באף לקוח. אין
        // שום רמז (קוד שגיאה שונה, הודעה שונה) שהתיק הזה בכלל קיים אצל לקוח אחר
        Assert.Contains("No incident found", result);
        Assert.DoesNotContain("ERR_TENANT_B", result);
    }

    [Fact]
    public async Task GetIncidentByCaseNumber_UnknownCaseNumberAltogether_ReturnsSameNotFoundShape()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantAProvider = new FakeTenantProvider("tenant-a");
        using var contextA = CreateContext(dbName, tenantAProvider, new FakeUserProvider());
        var toolsA = CreateTools(contextA, tenantAProvider, new FakeUserProvider());

        var result = await toolsA.GetIncidentByCaseNumber("DOES-NOT-EXIST-ANYWHERE", CancellationToken.None);

        Assert.Contains("No incident found", result);
    }

    // == list_open_incidents: פתוחות מול פתורות, ותמיד רק הטננט הנוכחי ==

    [Fact]
    public async Task ListOpenIncidents_ReturnsOnlyUnresolved_ForCurrentTenantOnly()
    {
        var dbName = Guid.NewGuid().ToString();

        using (var seedContext = CreateContext(dbName, new FakeTenantProvider("irrelevant-for-writes"), new FakeUserProvider()))
        {
            seedContext.SystemErrorIncidents.Add(BuildIncident("tenant-a", "OPEN-1", errorCode: "ERR_OPEN", isResolved: false));
            seedContext.SystemErrorIncidents.Add(BuildIncident("tenant-a", "CLOSED-1", errorCode: "ERR_CLOSED", isResolved: true));
            seedContext.SystemErrorIncidents.Add(BuildIncident("tenant-b", "OPEN-2", errorCode: "ERR_OTHER_TENANT", isResolved: false));
            await seedContext.SaveChangesAsync();
        }

        var tenantAProvider = new FakeTenantProvider("tenant-a");
        using var contextA = CreateContext(dbName, tenantAProvider, new FakeUserProvider());
        var toolsA = CreateTools(contextA, tenantAProvider, new FakeUserProvider());

        var result = await toolsA.ListOpenIncidents(CancellationToken.None);

        Assert.Contains("ERR_OPEN", result);
        Assert.DoesNotContain("ERR_CLOSED", result);
        Assert.DoesNotContain("ERR_OTHER_TENANT", result);
    }

    [Fact]
    public async Task ListOpenIncidents_NoOpenIncidents_ReturnsFriendlyEmptyMessage()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantAProvider = new FakeTenantProvider("tenant-a");
        using var contextA = CreateContext(dbName, tenantAProvider, new FakeUserProvider());
        var toolsA = CreateTools(contextA, tenantAProvider, new FakeUserProvider());

        var result = await toolsA.ListOpenIncidents(CancellationToken.None);

        Assert.Contains("No open incidents", result);
    }

    // == list_recent_incidents: חלון-הימים, כולל גם פתוחות וגם פתורות ==

    [Fact]
    public async Task ListRecentIncidents_FiltersByDaysWindow_ForCurrentTenantOnly()
    {
        var dbName = Guid.NewGuid().ToString();
        var now = DateTime.UtcNow;

        using (var seedContext = CreateContext(dbName, new FakeTenantProvider("irrelevant-for-writes"), new FakeUserProvider()))
        {
            seedContext.SystemErrorIncidents.Add(BuildIncident("tenant-a", "RECENT-1", errorCode: "ERR_RECENT", createdAt: now.AddDays(-1)));
            seedContext.SystemErrorIncidents.Add(BuildIncident("tenant-a", "OLD-1", errorCode: "ERR_OLD", createdAt: now.AddDays(-30)));
            seedContext.SystemErrorIncidents.Add(BuildIncident("tenant-b", "RECENT-OTHER-TENANT", errorCode: "ERR_OTHER_TENANT", createdAt: now.AddDays(-1)));
            await seedContext.SaveChangesAsync();
        }

        var tenantAProvider = new FakeTenantProvider("tenant-a");
        using var contextA = CreateContext(dbName, tenantAProvider, new FakeUserProvider());
        var toolsA = CreateTools(contextA, tenantAProvider, new FakeUserProvider());

        // חלון של 7 ימים (ברירת המחדל, days: null) - חייב לכלול את RECENT-1
        // (יום אחד אחורה) ולהחריג את OLD-1 (30 יום אחורה) ואת הלקוח האחר
        var result = await toolsA.ListRecentIncidents(days: null, CancellationToken.None);

        Assert.Contains("ERR_RECENT", result);
        Assert.DoesNotContain("ERR_OLD", result);
        Assert.DoesNotContain("ERR_OTHER_TENANT", result);
    }

    [Fact]
    public async Task ListRecentIncidents_WiderWindow_IncludesOlderIncident()
    {
        var dbName = Guid.NewGuid().ToString();
        var now = DateTime.UtcNow;

        using (var seedContext = CreateContext(dbName, new FakeTenantProvider("irrelevant-for-writes"), new FakeUserProvider()))
        {
            seedContext.SystemErrorIncidents.Add(BuildIncident("tenant-a", "OLD-1", errorCode: "ERR_OLD", createdAt: now.AddDays(-30)));
            await seedContext.SaveChangesAsync();
        }

        var tenantAProvider = new FakeTenantProvider("tenant-a");
        using var contextA = CreateContext(dbName, tenantAProvider, new FakeUserProvider());
        var toolsA = CreateTools(contextA, tenantAProvider, new FakeUserProvider());

        var result = await toolsA.ListRecentIncidents(days: 60, CancellationToken.None);

        Assert.Contains("ERR_OLD", result);
    }

    // == ביקורת (McpToolCallLog): שורה אחת בדיוק לכל קריאת כלי, עם ה-Tenant הנכון ==

    [Fact]
    public async Task EachToolCall_WritesExactlyOneAuditLogRow_ForTheCallingTenant()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantAProvider = new FakeTenantProvider("tenant-a");
        using var contextA = CreateContext(dbName, tenantAProvider, new FakeUserProvider(userId: 7));
        var toolsA = CreateTools(contextA, tenantAProvider, new FakeUserProvider(userId: 7));

        await toolsA.ListOpenIncidents(CancellationToken.None);

        // IgnoreQueryFilters כדי לבדוק בלי תלות בכך שה-Tenant-ה"נוכחי" של
        // הבדיקה עצמה תואם - רוצים לראות את כל השורות שבאמת נכתבו ל-DB
        var logs = await contextA.McpToolCallLogs.IgnoreQueryFilters().ToListAsync();

        var row = Assert.Single(logs);
        Assert.Equal("tenant-a", row.TenantId);
        Assert.Equal(7, row.UserId);
        Assert.Equal("list_open_incidents", row.ToolName);
        Assert.True(row.Success);
    }

    [Fact]
    public async Task FailingToolCall_ExceptionStillPropagates_AuditAttemptDoesNotMaskIt()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantAProvider = new FakeTenantProvider("tenant-a");
        using var contextA = CreateContext(dbName, tenantAProvider, new FakeUserProvider());
        var toolsA = CreateTools(contextA, tenantAProvider, new FakeUserProvider());

        using var alreadyCancelled = new CancellationTokenSource();
        alreadyCancelled.Cancel();

        // ה-token המבוטל-מראש גורם לשאילתה בתוך הכלי להיכשל (ExecuteToolAsync
        // מנסה *גם* לכתוב שורת-ביקורת ב-finally, שעלולה בעצמה להיכשל מאותה
        // סיבה) - בכל מקרה, החריגה המקורית חייבת לצאת ללקוח, לא "להיבלע"
        // בשקט על ידי לוגיקת הביקורת
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => toolsA.ListOpenIncidents(alreadyCancelled.Token));
    }

    // == McpAuditLogger בבדיקה ישירה - גם רישום הצלחה וגם רישום כישלון ==

    [Fact]
    public async Task McpAuditLogger_LogAsync_PersistsSuccessAndFailureRowsCorrectly()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantProvider = new FakeTenantProvider("tenant-a");
        using var context = CreateContext(dbName, tenantProvider, new FakeUserProvider(userId: 3));
        var auditLogger = new McpAuditLogger(context, tenantProvider, new FakeUserProvider(userId: 3), NullLogger<McpAuditLogger>.Instance);

        await auditLogger.LogAsync("list_open_incidents", success: true);
        await auditLogger.LogAsync("get_incident_by_case_number", success: false);

        var logs = await context.McpToolCallLogs.IgnoreQueryFilters().OrderBy(l => l.Id).ToListAsync();

        Assert.Equal(2, logs.Count);
        Assert.True(logs[0].Success);
        Assert.Equal("list_open_incidents", logs[0].ToolName);
        Assert.False(logs[1].Success);
        Assert.Equal("get_incident_by_case_number", logs[1].ToolName);
        Assert.All(logs, l => Assert.Equal("tenant-a", l.TenantId));
        Assert.All(logs, l => Assert.Equal(3, l.UserId));
    }
}
