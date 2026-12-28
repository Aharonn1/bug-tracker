using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyBackendApi.Data;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Notifications;
using MyBackendApi.Services.Tenancy;

namespace MyBackendApi.Tests;

public class IncidentAlertWorkerTests
{
    private sealed class NoTenant : ICurrentTenantProvider
    {
        public string TenantId => throw new InvalidOperationException("אין בקשת HTTP ברקע");
    }

    private sealed class NoUser : ICurrentUserProvider
    {
        public int? UserId => null;
        public bool IsAdmin => false;
        public bool IsSiteAdmin => false;
        public bool IsAdminOrAbove => false;
    }

    private sealed class RecordingSender : IIncidentAlertSender
    {
        public List<(string To, IncidentAlertEmail Email)> Sent { get; } = [];
        public string? FailFor { get; set; }

        public Task SendAsync(IReadOnlyList<AlertRecipient> recipients, IncidentAlertEmail email, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (recipients.Any(r => r.Email == FailFor)) throw new HttpRequestException("SendGrid 500");
            Sent.AddRange(recipients.Select(r => (r.Email, email)));
            return Task.CompletedTask;
        }
    }

    private readonly RecordingSender _sender = new();
    private readonly IncidentAlertQueue _queue = new();
    private readonly IncidentAlertWorker _worker;

    public IncidentAlertWorkerTests()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection()
            .AddMemoryCache()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName))
            .AddScoped<ICurrentTenantProvider, NoTenant>()
            .AddScoped<ICurrentUserProvider, NoUser>()
            .AddScoped<ErrorCatalogCacheService>()
            .AddScoped<DeploymentHistoryService>()
            .BuildServiceProvider();

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.AddRange(
            MakeUser("site@x", UserRole.SiteAdmin, "default-tenant"),
            MakeUser("a@x", UserRole.Admin, "office-a"),
            MakeUser("b@x", UserRole.Admin, "office-b"),
            MakeUser("left@x", UserRole.Admin, "office-a", active: false),
            MakeUser("employee@x", UserRole.User, "office-a"));
        db.ErrorCatalogs.Add(new ErrorCatalog { ErrorCode = "BOOM", Category = "c", Subsystem = "s", HebrewDescription = "d", SeverityLevel = IncidentSeverity.Critical });
        db.SaveChanges();

        _worker = new IncidentAlertWorker(
            _queue, services.GetRequiredService<IServiceScopeFactory>(), _sender, NullLogger<IncidentAlertWorker>.Instance);
    }

    private static User MakeUser(string email, UserRole role, string tenantId, bool active = true) =>
        new() { Email = email, FullName = email, PasswordHash = "x", Role = role, TenantId = tenantId, IsActive = active };

    private static IncidentAlert MakeAlert(long id, string tenantId, string code = "MINOR", string? message = null) =>
        new(id, tenantId, code, message ?? $"message-{id}", null, $"fingerprint-{id}", DateTime.UtcNow, IncidentAlertKind.New);

    [Fact]
    public async Task HundredsOfFaults_BecomeOneEmailPerRecipient_AndManagersSeeOnlyTheirOffice()
    {
        for (var i = 1; i <= 200; i++) _queue.Add(MakeAlert(i, i <= 150 ? "office-a" : "office-b"));

        await _worker.FlushAsync(CancellationToken.None);

        Assert.Equal(["a@x", "b@x", "site@x"], _sender.Sent.Select(s => s.To).Order());
        var siteAdmin = _sender.Sent.Single(s => s.To == "site@x").Email;
        Assert.Contains("200 תקלות", siteAdmin.Subject);
        Assert.Contains("- office-a: 150", siteAdmin.Body);
        Assert.Contains("- office-b: 50", siteAdmin.Body);
        Assert.Contains("ועוד 150 תקלות", siteAdmin.Body);
        Assert.DoesNotContain("office-a", _sender.Sent.Single(s => s.To == "b@x").Email.Body);
    }

    [Fact]
    public async Task CriticalFault_IsDetailedEvenWhenManyOthersAreNewer()
    {
        _queue.Add(MakeAlert(1, "office-a", "BOOM", "the critical one"));
        for (var i = 2; i <= 100; i++) _queue.Add(MakeAlert(i, "office-a"));

        await _worker.FlushAsync(CancellationToken.None);

        Assert.All(_sender.Sent, s => Assert.Contains("the critical one", s.Email.Body));
    }

    [Fact]
    public async Task SingleFault_KeepsTheDetailedFormat()
    {
        _queue.Add(MakeAlert(7, "office-b", "BOOM"));

        await _worker.FlushAsync(CancellationToken.None);

        Assert.All(_sender.Sent, s => Assert.Equal("[תקרית חדשה] BOOM - office-b", s.Email.Subject));
    }

    [Fact]
    public async Task Spike_HasItsOwnEmail_AndANewFaultThatSpikedIsCountedOnce()
    {
        var spike = new IncidentSpike(20, 0.5);
        _queue.Add(MakeAlert(1, "office-a") with { Kind = IncidentAlertKind.Known, Spike = spike });
        _queue.Add(MakeAlert(2, "office-b"));
        _queue.Add(MakeAlert(2, "office-b") with { Kind = IncidentAlertKind.Known, Spike = spike });

        await _worker.FlushAsync(CancellationToken.None);

        var known = _sender.Sent.Single(s => s.To == "a@x").Email;
        Assert.StartsWith("[זינוק בתקלה]", known.Subject);
        Assert.Contains("ממוצע של 0.5 לשעה", known.Body);
        Assert.StartsWith("[תקרית חדשה]", _sender.Sent.Single(s => s.To == "b@x").Email.Subject);
        var summary = _sender.Sent.Single(s => s.To == "site@x").Email;
        Assert.Contains("2 תקלות", summary.Subject);
        Assert.Contains("- חדשות: 1", summary.Body);
        Assert.Contains("זינקו בכמות הדיווחים: 2", summary.Body);
    }

    [Fact]
    public async Task SameFaultInSeveralOffices_IsOneLineForTheSiteAdmin_AndOfficesDoNotSeeEachOther()
    {
        _queue.Add(MakeAlert(1, "office-a", message: "same") with { Fingerprint = "f" });
        _queue.Add(MakeAlert(2, "office-b", message: "same") with { Fingerprint = "f" });
        _queue.Add(MakeAlert(3, "office-b", message: "other"));

        await _worker.FlushAsync(CancellationToken.None);

        var siteAdmin = _sender.Sent.Single(s => s.To == "site@x").Email.Body;
        Assert.Contains("- 2 משרדים | Medium | MINOR | office-a, office-b", siteAdmin);
        Assert.Single(siteAdmin.Split('\n'), line => line.Trim() == "same");
        Assert.Contains("- #3 |", siteAdmin);
        Assert.DoesNotContain("office-a", _sender.Sent.Single(s => s.To == "b@x").Email.Body);
    }

    [Fact]
    public async Task FailedEmail_IsRetriedOnlyForWhoDidNotGetIt()
    {
        _sender.FailFor = "site@x";
        _queue.Add(MakeAlert(1, "office-a"));
        await _worker.FlushAsync(CancellationToken.None);
        Assert.Equal(["a@x"], _sender.Sent.Select(s => s.To));

        _sender.FailFor = null;
        _sender.Sent.Clear();
        _queue.Add(MakeAlert(2, "office-b"));
        await _worker.FlushAsync(CancellationToken.None);

        Assert.Equal(["b@x", "site@x"], _sender.Sent.Select(s => s.To).Order());
        Assert.Contains("2 תקלות", _sender.Sent.Single(s => s.To == "site@x").Email.Subject);
    }

    [Fact]
    public async Task Shutdown_SendsWhatWasCollected()
    {
        await _worker.StartAsync(CancellationToken.None);
        _queue.Add(MakeAlert(1, "office-a"));

        await _worker.StopAsync(CancellationToken.None);

        Assert.Equal(["a@x", "site@x"], _sender.Sent.Select(s => s.To).Order());
    }
}
