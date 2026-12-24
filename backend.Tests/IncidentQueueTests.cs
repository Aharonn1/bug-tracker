using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyBackendApi.Data;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Deduplication;
using MyBackendApi.Services.Interfaces;
using MyBackendApi.Services.Queues;
using MyBackendApi.Services.Realtime;
using MyBackendApi.Services.Tenancy;
using Xunit;

namespace MyBackendApi.Tests;

// ClaimBatchAsync הוא SQL Server גולמי (READPAST) ולכן לא נבדק כאן מול InMemory
public class IncidentQueueTests
{
    private sealed class NoTenant : ICurrentTenantProvider
    {
        public string TenantId => throw new MissingTenantException("אין בקשת HTTP ברקע");
    }

    private sealed class NoUser : ICurrentUserProvider
    {
        public int? UserId => null;
        public bool IsAdmin => false;
        public bool IsSiteAdmin => false;
        public bool IsAdminOrAbove => false;
    }

    private sealed class RecordingNotifications : IIncidentNotificationService
    {
        public List<bool> Reopened { get; } = [];

        public Task NotifyIncidentOpenedAsync(SystemErrorIncident incident, bool reopened, CancellationToken ct = default)
        {
            Reopened.Add(reopened);
            return Task.CompletedTask;
        }
    }

    private readonly RecordingNotifications _notifications = new();

    private readonly ServiceProvider _services;

    public IncidentQueueTests()
    {
        var dbName = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddLogging()
            .AddMemoryCache()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName))
            .AddScoped<ICurrentTenantProvider, NoTenant>()
            .AddScoped<ICurrentUserProvider, NoUser>()
            .AddSingleton<IIncidentNotificationService>(_notifications)
            .AddScoped<IIncidentService, IncidentService>()
            .AddScoped<ErrorCatalogCacheService>()
            .AddScoped<IncidentPushNotifier>()
            .AddSingleton<ErrorDeduplicationService>()
            .AddSignalR().Services
            .BuildServiceProvider();
    }

    private IServiceScopeFactory ScopeFactory => _services.GetRequiredService<IServiceScopeFactory>();

    private AppDbContext CreateContext() => _services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    private IncidentIngestionWorker CreateWorker() => new(
        new IncidentQueue(ScopeFactory),
        ScopeFactory,
        new ConfigurationBuilder().Build(),
        NullLogger<IncidentIngestionWorker>.Instance);

    private static CreateIncidentDto MakeDto(string errorMessage) => new(
        TenantId: "cohen-gold-law",
        ErrorCode: "TEST",
        CaseNumber: null,
        ExternalReferenceId: null,
        ClientStationId: null,
        UserId: null,
        ErrorMessage: errorMessage,
        StackTrace: null,
        RawPayload: null);

    private async Task<PendingIncidentReport> EnqueueAsync(string errorMessage)
    {
        await new IncidentQueue(ScopeFactory).QueueIncidentAsync(MakeDto(errorMessage));
        return await CreateContext().PendingIncidentReports.OrderBy(p => p.Id).LastAsync();
    }

    [Fact]
    public async Task AcceptedReport_IsStored_BeforeQueueingReturns()
    {
        await new IncidentQueue(ScopeFactory).QueueIncidentAsync(MakeDto("boom"));

        var stored = await CreateContext().PendingIncidentReports.SingleAsync();
        Assert.Contains("boom", stored.DtoJson);
        Assert.Null(stored.LockedUntil);
    }

    [Fact]
    public async Task ReportThatCannotBeStored_IsRefused_NotAccepted()
    {
        var withoutDatabase = new ServiceCollection().BuildServiceProvider();
        var queue = new IncidentQueue(withoutDatabase.GetRequiredService<IServiceScopeFactory>());

        await Assert.ThrowsAsync<IncidentQueueUnavailableException>(() => queue.QueueIncidentAsync(MakeDto("boom")));
    }

    [Fact]
    public async Task ProcessedReports_LeaveTheQueue_AndAreCounted()
    {
        var worker = CreateWorker();
        await worker.ProcessAsync(await EnqueueAsync("boom"), CancellationToken.None);
        await worker.ProcessAsync(await EnqueueAsync("boom"), CancellationToken.None);

        var context = CreateContext();
        var incident = await context.SystemErrorIncidents.IgnoreQueryFilters().SingleAsync();
        Assert.Equal("cohen-gold-law", incident.TenantId);
        Assert.Equal(2, incident.OccurrencesCount);
        Assert.Empty(context.PendingIncidentReports);
        Assert.Empty(context.FailedIncidentIngestions);
    }

    private async Task ResolveAsync(DateTime resolvedAt)
    {
        var context = CreateContext();
        var incident = await context.SystemErrorIncidents.IgnoreQueryFilters().SingleAsync();
        incident.IsResolved = true;
        incident.Status = IncidentStatus.Closed;
        incident.ResolvedAt = resolvedAt;
        incident.ResolutionNotes = "fixed once";
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task ResolvedFaultThatComesBack_IsReopened_WithOneAlert()
    {
        var worker = CreateWorker();
        await worker.ProcessAsync(await EnqueueAsync("boom"), CancellationToken.None);
        await ResolveAsync(DateTime.UtcNow);
        var resolvedAt = DateTime.UtcNow;

        await worker.ProcessAsync(await EnqueueAsync("boom"), CancellationToken.None);
        await worker.ProcessAsync(await EnqueueAsync("boom"), CancellationToken.None);

        var incident = await CreateContext().SystemErrorIncidents.IgnoreQueryFilters().SingleAsync();
        Assert.False(incident.IsResolved);
        Assert.Null(incident.ResolvedAt);
        Assert.Equal(IncidentStatus.New, incident.Status);
        Assert.Equal("fixed once", incident.ResolutionNotes);
        Assert.True(incident.LastOpenedAt >= resolvedAt);
        Assert.Equal([false, true], _notifications.Reopened);
    }

    [Fact]
    public async Task ReportReceivedBeforeTheFix_DoesNotReopen()
    {
        var worker = CreateWorker();
        await worker.ProcessAsync(await EnqueueAsync("boom"), CancellationToken.None);
        var waiting = await EnqueueAsync("boom");
        await ResolveAsync(DateTime.UtcNow);

        await worker.ProcessAsync(waiting, CancellationToken.None);

        var incident = await CreateContext().SystemErrorIncidents.IgnoreQueryFilters().SingleAsync();
        Assert.True(incident.IsResolved);
        Assert.Equal(2, incident.OccurrencesCount);
        Assert.Equal([false], _notifications.Reopened);
    }

    [Fact]
    public async Task ReportThatFails_MovesToDeadLetter_AndLeavesTheQueue()
    {
        var seed = CreateContext();
        var broken = new PendingIncidentReport { DtoJson = "not json" };
        seed.Add(broken);
        await seed.SaveChangesAsync();

        await CreateWorker().ProcessAsync(broken, CancellationToken.None);

        var context = CreateContext();
        Assert.Equal("not json", (await context.FailedIncidentIngestions.SingleAsync()).DtoJson);
        Assert.Empty(context.PendingIncidentReports);
    }
}
