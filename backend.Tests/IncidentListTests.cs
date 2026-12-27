using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MyBackendApi.Data;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Common;
using MyBackendApi.Models.DTOs.Responses;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Deduplication;
using MyBackendApi.Services.Interfaces;
using MyBackendApi.Services.Realtime;
using MyBackendApi.Services.Tenancy;

namespace MyBackendApi.Tests;

public class IncidentListTests
{
    private sealed class Caller : ICurrentTenantProvider, ICurrentUserProvider
    {
        public string TenantId { get; set; } = "office-a";
        public bool IsSiteAdmin { get; set; }
        public int? UserId => 1;
        public bool IsAdmin => !IsSiteAdmin;
        public bool IsAdminOrAbove => true;
    }

    private sealed class NoNotifications : IIncidentNotificationService
    {
        public Task NotifyIncidentOpenedAsync(SystemErrorIncident incident, bool reopened, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyIncidentSpikeAsync(SystemErrorIncident incident, IncidentSpike spike, CancellationToken ct = default) => Task.CompletedTask;
    }

    private readonly Caller _caller = new();
    private readonly AppDbContext _db;
    private readonly IIncidentService _service;
    private readonly DeploymentHistoryService _deployments;

    public IncidentListTests()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection()
            .AddLogging()
            .AddMemoryCache()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName))
            .AddSingleton<ICurrentTenantProvider>(_caller)
            .AddSingleton<ICurrentUserProvider>(_caller)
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
        _deployments = services.GetRequiredService<DeploymentHistoryService>();

        AddOffice("office-a", incidents: 5);
        AddOffice("office-b", incidents: 2);
    }

    private void AddOffice(string tenantId, int incidents)
    {
        var employee = new User { Email = $"e@{tenantId}", FullName = "e", PasswordHash = "x", Role = UserRole.User, TenantId = tenantId };
        _db.Users.Add(employee);
        _db.SaveChanges();
        for (var n = 0; n < incidents; n++)
        {
            _db.SystemErrorIncidents.Add(new SystemErrorIncident
            {
                TenantId = tenantId, ErrorCode = "X", ErrorMessage = "m", ErrorFingerprintHash = $"f{n}",
                CreatedAt = DateTime.UtcNow, LastOpenedAt = DateTime.UtcNow.AddMinutes(-n),
                Details = new IncidentDetailPayload { ClientCodeLocationFilePath = "backend/File.cs" },
                Reporters = [new IncidentReporter { UserId = employee.Id }],
            });
        }
        _db.SaveChanges();
    }

    private Task<PagedResultDto<IncidentResponseDto>> ListAsync(int page = 1, int pageSize = 50) =>
        _service.GetAllIncidentsAsync(excludeSiteAdminOnlyIncidents: !_caller.IsSiteAdmin, page: page, pageSize: pageSize);

    [Theory]
    [InlineData("office-a", 5)]
    [InlineData("office-b", 2)]
    public async Task Manager_SeesOnlyTheirOffice(string office, int expected)
    {
        _caller.TenantId = office;

        var result = await ListAsync();

        Assert.Equal(expected, result.TotalCount);
        Assert.Equal(expected, result.Items.Count);
        Assert.All(result.Items, i => Assert.Equal(office, i.TenantId));
        Assert.Equal(expected, await _service.GetNewIncidentsCountAsync(DateTime.MinValue, excludeSiteAdminOnlyIncidents: true));
    }

    [Fact]
    public async Task SiteAdmin_SeesAllOffices()
    {
        _caller.IsSiteAdmin = true;

        Assert.Equal(7, (await ListAsync()).TotalCount);
    }

    [Theory]
    [InlineData(1, 2, 2)] // עמוד מלא, ויש עוד
    [InlineData(3, 2, 1)] // העמוד האחרון
    [InlineData(4, 2, 0)] // אחרי הסוף
    [InlineData(1, 5, 5)] // בדיוק עמוד אחד מלא
    [InlineData(1, 50, 5)] // הכול בעמוד הראשון, בלי שאילתת ספירה
    public async Task TotalCount_IsTheWholeListOnEveryPage(int page, int pageSize, int itemsOnPage)
    {
        var result = await ListAsync(page, pageSize);

        Assert.Equal(5, result.TotalCount);
        Assert.Equal(itemsOnPage, result.Items.Count);
    }

    [Fact]
    public async Task NewDeployment_IsUsedRightAfterItIsRecorded()
    {
        Assert.Equal("main", (await ListAsync()).Items[0].CodeLocationRef);

        await _deployments.RecordDeploymentAsync("backend", "abc123");
        foreach (var incident in _db.SystemErrorIncidents) incident.CreatedAt = DateTime.UtcNow.AddMinutes(1);
        await _db.SaveChangesAsync();

        Assert.Equal("abc123", (await ListAsync()).Items[0].CodeLocationRef);
    }
}
