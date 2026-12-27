using System.Text;
using System.Text.Json;
using Azure.Monitor.Query.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyBackendApi.Controllers;
using MyBackendApi.Data;
using MyBackendApi.Services.Agent;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Queues;
using MyBackendApi.Services.Tenancy;
using Xunit;

namespace MyBackendApi.Tests;

public class AzureInfrastructureHealthTests
{
    [Fact]
    public void Extract_ReturnsTheSumForCountedMetricsAndTheAverageForTheRest()
    {
        var value = MonitorQueryModelFactory.MetricValue(DateTimeOffset.UtcNow, average: 1, total: 240);
        var metric = MonitorQueryModelFactory.MetricResult(
            "id", "type", "Requests", MetricUnit.Count,
            [MonitorQueryModelFactory.MetricTimeSeriesElement(new Dictionary<string, string>(), [value])]);

        double? Read(MetricAggregationType aggregation) =>
            AzureResourceMetricsReader.Extract([metric], ["Requests"], aggregation)["Requests"].Single().Value;

        Assert.Equal(240, Read(MetricAggregationType.Total));
        Assert.Equal(1, Read(MetricAggregationType.Average));
    }

    [Theory]
    [InlineData("Fired", 1)]
    [InlineData("Resolved", 0)] // הודעת "הסתדר" אינה התרעה נוספת
    public async Task AzureAlert_IsRecordedOnlyWhenItFires(string monitorCondition, int expected)
    {
        var dbName = Guid.NewGuid().ToString();
        using var services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName))
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor())
            .AddScoped<ICurrentTenantProvider, HttpContextTenantProvider>()
            .AddScoped<ICurrentUserProvider, HttpContextCurrentUserProvider>()
            .BuildServiceProvider();
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var http = new DefaultHttpContext();
        http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { data = new { essentials = new { alertRule = "backend-cpu-high-alert", monitorCondition } } })));
        var controller = new AzureAlertsController(
            new IncidentQueue(services.GetRequiredService<IServiceScopeFactory>()),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Monitoring:WebhookSecret"] = "s" }).Build(),
            db, NullLogger<AzureAlertsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };

        Assert.IsType<AcceptedResult>(await controller.ReceiveAzureMonitorAlert("s", CancellationToken.None));

        Assert.Equal(expected, await db.AzureAlertOccurrences.CountAsync());
        Assert.Equal(expected, await db.PendingIncidentReports.CountAsync());
    }

    [Theory]
    [InlineData("2026-12-10T08:00:00Z", "2026-12-10T20:00:00Z", true)]  // אותו יום
    [InlineData("2026-12-10T08:00:00Z", "2026-12-12T08:00:00Z", false)] // נכתב לפני יומיים, החודש ממשיך
    [InlineData("2026-12-31T20:00:00Z", "2027-01-01T08:00:00Z", false)] // נכתב לפני שהחודש נגמר
    [InlineData("2027-01-01T08:00:00Z", "2027-06-01T08:00:00Z", true)]  // נכתב על חודש שלם
    public void MonthlyNarrative_IsReusedOnlyWhileItDescribesTheMonth(string generatedAt, string now, bool expected)
    {
        static DateTime Utc(string s) => DateTimeOffset.Parse(s).UtcDateTime;

        Assert.Equal(expected, AzureHealthNarrativeService.IsStillValid(Utc(generatedAt), 2026, 12, Utc(now)));
    }
}
