using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using MyBackendApi.Data;
using MyBackendApi.Models.DTOs.Telemetry;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Queues;
using MyBackendApi.Services.Tenancy;
using Xunit;

namespace MyBackendApi.Tests;

public class InternetCheckServiceTests
{
    private const string Bezeq = "192.0.2.7";
    private const string OtherProvider = "198.51.100.7";
    private readonly ServiceProvider _services;

    public InternetCheckServiceTests()
    {
        var dbName = Guid.NewGuid().ToString();
        var directory = new InternetProviderDirectory();
        directory.Load(typeof(InternetCheckServiceTests).Assembly.GetManifestResourceStream("MyBackendApi.Tests.TestData.providers.mmdb")!);

        _services = new ServiceCollection()
            .AddLogging()
            .AddMemoryCache()
            .AddSingleton(directory)
            .AddSingleton<IncidentQueue>()
            .AddSingleton<ICurrentTenantProvider, NoTenant>()
            .AddSingleton<ICurrentUserProvider, NoUser>()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName))
            .AddScoped<InternetCheckService>()
            .BuildServiceProvider();
    }

    private async Task<T> With<T>(Func<InternetCheckService, AppDbContext, Task<T>> action)
    {
        using var scope = _services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<InternetCheckService>(), scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    // googleMs מהיר = האיטיות אצלנו, איטי = אצל הלקוח
    private Task ProbeAsync(string office, int user, double latencyMs = 40, double googleMs = 900, string address = Bezeq) => With(async (service, _) =>
    {
        var probe = new ClientTelemetryProbeDto(office, null, latencyMs, null, null, 5, null, 8, 8, 5, 0, "", "", googleMs, 0);
        await service.RecordProbeAsync(office, user, address, probe, new TelemetryAnalysisService().AnalyzeClientMetrics(probe), default);
        return true;
    });

    private Task<List<string>> QueuedAsync() => With((_, db) => db.PendingIncidentReports.Select(r => r.DtoJson).ToListAsync());

    [Theory]
    [InlineData(40, 900, InternetProblem.None)]
    [InlineData(800, 900, InternetProblem.Client)]
    [InlineData(800, 20, InternetProblem.Server)]
    public async Task RecordProbe_SavesProviderAndWhoseProblem_WithoutTheAddress(double latency, double google, InternetProblem expected)
    {
        await ProbeAsync("office-a", 1, latency, google);

        var check = await With((_, db) => db.InternetChecks.SingleAsync());
        Assert.Equal(expected, check.Problem);
        Assert.Equal("בזק בינלאומי", check.Provider);
        Assert.DoesNotContain(typeof(InternetCheck).GetProperties(), p => Equals(p.GetValue(check), Bezeq));
    }

    [Fact]
    public async Task ThreeOfficesOfOneProvider_OpenOneIncident()
    {
        await ProbeAsync("office-a", 1, 800);
        await ProbeAsync("office-a", 2, 800);
        await ProbeAsync("office-b", 3, 800);
        await ProbeAsync("office-x", 9, 800, address: OtherProvider);
        await ProbeAsync("test-office-001", 8, 800);
        Assert.Empty(await QueuedAsync());

        await ProbeAsync("office-c", 4, 800);
        await ProbeAsync("office-d", 5, 800);

        Assert.Contains(InternetCheckService.ProviderFaultCode, Assert.Single(await QueuedAsync()));
    }

    [Fact]
    public async Task FewSlowOfficesOutOfMany_AreNotAProviderFault()
    {
        for (var i = 0; i < 4; i++) await ProbeAsync($"fine-{i}", 100 + i);
        for (var i = 0; i < 3; i++) await ProbeAsync($"slow-{i}", 200 + i, 800);

        Assert.Empty(await QueuedAsync());
    }

    [Fact]
    public async Task OurSlowServer_IsNotAProviderFault()
    {
        for (var i = 0; i < 4; i++) await ProbeAsync($"office-{i}", i, 800, googleMs: 20);

        Assert.Empty(await QueuedAsync());
    }

    [Fact]
    public async Task OfficeNow_CountsLatestCheckOfColleaguesOnTheSameLine()
    {
        await ProbeAsync("office-a", 1, 800);
        await ProbeAsync("office-a", 2, 800);
        await ProbeAsync("office-a", 3, 800);
        await Task.Delay(20);
        await ProbeAsync("office-a", 3);
        await ProbeAsync("office-a", 4, 800, address: OtherProvider);
        await ProbeAsync("office-b", 5, 800);

        Assert.Equal(new OfficeInternetNowDto(2, 1), await With((service, _) => service.GetOfficeNowAsync("office-a", 1, Bezeq, default)));
    }

    [Fact]
    public async Task History_IsOfOneOffice_AndFullReportsAreListedButNotCountedAsChecks()
    {
        await ProbeAsync("office-a", 1, 800);
        await ProbeAsync("office-a", 2);
        await ProbeAsync("office-b", 3, 800);
        await With(async (service, _) =>
        {
            await service.RecordReportAsync("office-a", 1, Bezeq, Report, default);
            return true;
        });

        var history = await With((service, _) => service.GetOfficeHistoryAsync("office-a", default));
        Assert.Equal((2, 1), (history.UsersChecked, history.UsersWithProblem));
        Assert.Equal((420, 90, 10), (history.AverageLatencyMs, history.AverageDownloadMbps, history.AverageUploadMbps));
        Assert.Equal((2, 1), (history.Hours.Sum(h => h.Checks), history.Hours.Sum(h => h.ClientProblems)));
        var report = Assert.Single(history.Reports);
        Assert.Equal(("תקין", 90, "בזק בינלאומי"), (report.Verdict, report.DownloadMbps, report.Provider));
    }

    private static readonly SaveInternetReportDto Report = new("תקין", true, 35, 8, 5, 0, 90, 10, "Healthy");

    [Theory]
    [InlineData("2026-12-31T06:59", null)] // 08:59 בחורף
    [InlineData("2026-12-31T07:00", "2026-12-31T07:00")]
    [InlineData("2026-12-31T12:30", "2026-12-31T10:00")]
    [InlineData("2026-12-31T21:30", "2026-12-31T13:00")]
    [InlineData("2026-07-01T06:00", "2026-07-01T06:00")] // 09:00 בקיץ
    public void ReportTimes_AreInIsraelTime(string now, string? expected)
    {
        static DateTime Utc(string text) => DateTime.SpecifyKind(DateTime.Parse(text), DateTimeKind.Utc);
        Assert.Equal(expected is null ? null : Utc(expected), InternetCheckService.LatestReportTimeUtc(Utc(now)));
    }

    [Fact]
    public async Task OneComputerPerOfficeAndLine_IsAskedForAReport()
    {
        Task<bool> Claim(string office, string address) => With((service, _) => service.TryClaimReportAsync(office, address, default));
        // לפני 09:00 בישראל אף אחד לא נבחר
        var open = InternetCheckService.LatestReportTimeUtc(DateTime.UtcNow) is not null;

        Assert.Equal(open, await Claim("office-a", Bezeq));
        Assert.False(await Claim("office-a", Bezeq));
        Assert.Equal(open, await Claim("office-a", OtherProvider));
        Assert.Equal(open, await Claim("office-b", Bezeq));

        await With(async (service, _) =>
        {
            await service.RecordReportAsync("office-c", 1, Bezeq, Report, default);
            return true;
        });
        Assert.False(await Claim("office-c", Bezeq));
    }

    private sealed class NoTenant : ICurrentTenantProvider
    {
        public string TenantId => "default-tenant";
    }

    private sealed class NoUser : ICurrentUserProvider
    {
        public int? UserId => null;
        public bool IsAdmin => false;
        public bool IsSiteAdmin => false;
        public bool IsAdminOrAbove => false;
    }
}
