using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MyBackendApi.Controllers;
using MyBackendApi.Data;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Queues;
using MyBackendApi.Services.Tenancy;
using Xunit;

namespace MyBackendApi.Tests;

public class IncidentIngestAddressTests
{
    private const string PayloadFromSender = """{"clientIp":"9.9.9.9"}""";

    [Theory]
    [InlineData("test-office-007", """{"clientIp":"203.0.113.7"}""")] // הכתובת שהשרת ראה, לא זו שהשולח כתב
    [InlineData("cohen-gold-law", PayloadFromSender)] // במשרד אמיתי הכתובת לא נרשמת
    public async Task Ingest_RecordsTheSenderAddressOnlyForTestOffices(string office, string expectedPayload)
    {
        var http = new DefaultHttpContext();
        http.Request.Headers["X-Tenant-Id"] = office;
        http.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
        var accessor = new HttpContextAccessor { HttpContext = http };
        var dbName = Guid.NewGuid().ToString();
        using var services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName))
            .AddSingleton<IHttpContextAccessor>(accessor)
            .AddScoped<ICurrentTenantProvider, HttpContextTenantProvider>()
            .AddScoped<ICurrentUserProvider, HttpContextCurrentUserProvider>()
            .BuildServiceProvider();
        using var scope = services.CreateScope();
        var controller = new IncidentsController(
            null!, new IncidentQueue(services.GetRequiredService<IServiceScopeFactory>()), null!, null!, null!, null!,
            scope.ServiceProvider.GetRequiredService<ICurrentTenantProvider>(),
            scope.ServiceProvider.GetRequiredService<ICurrentUserProvider>(), null!, null!, null!)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };

        await controller.IngestIncident(
            new CreateIncidentDto(office, "TEST", null, null, null, null, "x", null, PayloadFromSender), CancellationToken.None);

        var saved = await scope.ServiceProvider.GetRequiredService<AppDbContext>().PendingIncidentReports.SingleAsync();
        Assert.Equal(expectedPayload, JsonSerializer.Deserialize<CreateIncidentDto>(saved.DtoJson)!.RawPayload);
    }
}
