using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MyBackendApi.Data;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Deduplication;
using MyBackendApi.Services.Interfaces;
using MyBackendApi.Services.Realtime;
using MyBackendApi.Services.Tenancy;

namespace MyBackendApi.Tests;

public class IncidentStatsTests
{
    private sealed class MainOffice : ICurrentTenantProvider
    {
        public string TenantId => "default-tenant";
    }

    private sealed class SiteAdmin : ICurrentUserProvider
    {
        public int? UserId => 1;
        public bool IsAdmin => true;
        public bool IsSiteAdmin => true;
        public bool IsAdminOrAbove => true;
    }

    private sealed class NoNotifications : IIncidentNotificationService
    {
        public Task NotifyIncidentOpenedAsync(SystemErrorIncident incident, bool reopened, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyIncidentSpikeAsync(SystemErrorIncident incident, IncidentSpike spike, CancellationToken ct = default) => Task.CompletedTask;
    }

    private readonly AppDbContext _db;
    private readonly IIncidentService _service;
    private readonly User _siteAdmin = new() { Email = "s@x", FullName = "s", PasswordHash = "x", Role = UserRole.SiteAdmin, TenantId = "default-tenant" };
    private readonly User _employee = new() { Email = "e@x", FullName = "e", PasswordHash = "x", Role = UserRole.User, TenantId = "office-a" };
    private int _nextId;

    public IncidentStatsTests()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection()
            .AddLogging()
            .AddMemoryCache()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName))
            .AddScoped<ICurrentTenantProvider, MainOffice>()
            .AddScoped<ICurrentUserProvider, SiteAdmin>()
            .AddScoped<IIncidentNotificationService, NoNotifications>()
            .AddScoped<IIncidentService, IncidentService>()
            .AddScoped<ErrorCatalogCacheService>()
            .AddScoped<DeploymentHistoryService>()
            .AddScoped<IncidentPushNotifier>()
            .AddSingleton<ErrorDeduplicationService>()
            .AddSignalR().Services
            .BuildServiceProvider().CreateScope().ServiceProvider;
        _db = services.GetRequiredService<AppDbContext>();
        _service = services.GetRequiredService<IIncidentService>();

        _db.Users.AddRange(_siteAdmin, _employee);
        _db.ErrorCatalogs.Add(new ErrorCatalog { ErrorCode = "BOOM", Category = "c", Subsystem = "s", HebrewDescription = "d", SeverityLevel = IncidentSeverity.Critical });
        _db.SaveChanges();
    }

    private void Add(string tenantId, User? reporter, int count = 1, string code = "UNKNOWN", bool resolved = false, int daysAgo = 0)
    {
        for (var i = 0; i < count; i++)
        {
            var at = DateTime.UtcNow.Date.AddDays(-daysAgo);
            var incident = new SystemErrorIncident
            {
                TenantId = tenantId, ErrorCode = code, ErrorMessage = "m", ErrorFingerprintHash = $"f{_nextId++}",
                IsResolved = resolved, CreatedAt = at, LastOpenedAt = at,
            };
            if (reporter is not null) incident.Reporters.Add(new IncidentReporter { UserId = reporter.Id });
            _db.SystemErrorIncidents.Add(incident);
        }
        _db.SaveChanges();
    }

    [Fact]
    public async Task OfficeSummaries_CountEveryFault_AlsoBeyondTheOldLimitOf200()
    {
        Add("office-a", _employee, daysAgo: 30);
        Add("office-b", null, count: 250);

        var summaries = (await _service.GetOfficeSummariesAsync()).ToDictionary(s => s.TenantId);

        Assert.Equal(1, summaries["office-a"].OpenCount);
        Assert.Equal(250, summaries["office-b"].OpenCount);
        Assert.Equal(251, await _service.GetOfficesOpenIncidentsCountAsync());
    }

    private async Task AddFault(string tenantId, string fingerprint, bool resolved = false, int hoursAgo = 0)
    {
        var incident = new SystemErrorIncident
        {
            TenantId = tenantId, ErrorCode = "BOOM", ErrorMessage = "m", ErrorFingerprintHash = fingerprint,
            OccurrencesCount = 3, IsResolved = resolved, LastSeenAt = DateTime.UtcNow.AddHours(-hoursAgo),
        };
        _db.SystemErrorIncidents.Add(incident);
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task CrossOfficeFaults_GroupOnlyWhatIsOpenAndActiveToday()
    {
        await AddFault("office-a", "shared");
        await AddFault("office-b", "shared");
        await AddFault("office-c", "shared", resolved: true);
        await AddFault("office-d", "shared", hoursAgo: 30);
        await AddFault("scale-test-tenant-1", "shared");
        await AddFault("office-a", "alone");

        var fault = Assert.Single(await _service.GetCrossOfficeFaultsAsync());

        Assert.Equal(["office-a", "office-b"], fault.TenantIds.Order());
        Assert.Equal(6, fault.OccurrencesCount);
        Assert.Equal((int)IncidentSeverity.Critical, fault.Severity);
    }

    [Fact]
    public async Task OfficeSummaries_LeaveOutTestActivityAndPlatformAlerts()
    {
        Add("office-a", _siteAdmin);
        Add("scale-test-tenant-7", null);
        Add("default-tenant", null);
        Assert.Empty(await _service.GetOfficeSummariesAsync());

        Add("default-tenant", _siteAdmin);
        Assert.Equal("default-tenant", Assert.Single(await _service.GetOfficeSummariesAsync()).TenantId);
    }

    [Fact]
    public async Task OfficeIncidents_ListOpenFaultsBeforeNewerResolvedOnes()
    {
        Add("office-a", _employee, daysAgo: 20);
        Add("office-a", _employee, count: 60, resolved: true);
        Add("office-b", null);

        var page = await _service.GetOfficeIncidentsAsync("office-a");

        Assert.Equal(61, page.TotalCount);
        Assert.False(page.Items.First().IsResolved);
    }

    [Fact]
    public async Task Stats_CountAllFaults_AndMatchTheFilteredList()
    {
        Add("office-a", _employee, count: 203);
        Add("office-a", _employee, count: 2, code: "BOOM", daysAgo: 3);
        Add("office-a", _employee, count: 4, code: "BOOM", resolved: true, daysAgo: 40);

        var stats = await _service.GetIncidentStatsAsync();
        Assert.Equal(205, stats.OpenCount);
        Assert.Equal(2, stats.OpenCriticalCount);
        Assert.Equal(203, stats.SeverityCounts[(int)IncidentSeverity.Medium]);
        Assert.Equal(6, stats.SeverityCounts[(int)IncidentSeverity.Critical]);
        Assert.Equal(14, stats.Daily.Count);
        Assert.Equal(203, stats.Daily[^1].Count);
        Assert.Equal(2, stats.Daily[^4].Count);

        Assert.Equal(2, (await _service.GetIncidentStatsAsync(unresolvedOnly: true)).SeverityCounts[(int)IncidentSeverity.Critical]);
        Assert.Equal(203, (await _service.GetAllIncidentsAsync(severity: IncidentSeverity.Medium)).TotalCount);
        Assert.Equal(6, (await _service.GetAllIncidentsAsync(severity: IncidentSeverity.Critical)).TotalCount);
        Assert.Equal(2, (await _service.GetAllIncidentsAsync(createdOn: DateTime.UtcNow.Date.AddDays(-3))).TotalCount);
    }
}
