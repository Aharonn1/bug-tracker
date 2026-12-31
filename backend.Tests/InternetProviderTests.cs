using System.IO.Compression;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MyBackendApi.Data;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Queues;
using MyBackendApi.Services.Tenancy;
using Xunit;

namespace MyBackendApi.Tests;

public class InternetProviderTests
{
    private const string BezeqAddress = "192.0.2.7";
    private const string OtherAddress = "198.51.100.7";

    private static Stream OpenList() =>
        typeof(InternetProviderTests).Assembly.GetManifestResourceStream("MyBackendApi.Tests.TestData.providers.mmdb")!;

    private static InternetProviderDirectory LoadedDirectory()
    {
        var directory = new InternetProviderDirectory();
        directory.Load(OpenList());
        return directory;
    }

    [Theory]
    [InlineData(BezeqAddress, "בזק בינלאומי")]
    [InlineData("::ffff:192.0.2.7", "בזק בינלאומי")]
    [InlineData(OtherAddress, "Example Net Ltd")]
    [InlineData("10.0.0.1", null)]
    [InlineData("2001:db8::1", null)]
    [InlineData("unknown", null)]
    [InlineData(null, null)]
    public void Find_ReturnsProviderName(string? address, string? expected) =>
        Assert.Equal(expected, LoadedDirectory().Find(address));

    [Fact]
    public void Find_BeforeListIsLoaded_ReturnsNull() =>
        Assert.Null(new InternetProviderDirectory().Find(BezeqAddress));

    [Fact]
    public async Task Refresh_FallsBackToPreviousMonth_ThenPicksUpTheNewOne()
    {
        var published = new HashSet<string> { "2026-12" };
        var web = new FakeWeb(published);
        var directory = new InternetProviderDirectory();
        var worker = new InternetProviderListWorker(directory, web, NullLogger<InternetProviderListWorker>.Instance);
        var newYear = new DateTime(2027, 1, 1);

        Assert.True(await worker.RefreshAsync(newYear, default));
        Assert.Equal("בזק בינלאומי", directory.Find(BezeqAddress));

        published.Add("2027-01");
        Assert.True(await worker.RefreshAsync(newYear.AddDays(1), default));
        Assert.True(await worker.RefreshAsync(newYear.AddDays(2), default));
        Assert.Equal(["2027-01", "2026-12", "2027-01"], web.RequestedMonths);
    }

    [Fact]
    public async Task Refresh_BrokenFile_KeepsTheLoadedList()
    {
        var directory = LoadedDirectory();
        var worker = new InternetProviderListWorker(
            directory, new FakeWeb(["2026-12"], broken: true), NullLogger<InternetProviderListWorker>.Instance);

        Assert.False(await worker.RefreshAsync(new DateTime(2026, 12, 31), default));
        Assert.Equal("בזק בינלאומי", directory.Find(BezeqAddress));
    }

    [Fact]
    public async Task Refresh_NothingPublished_ExplainsWhyThereIsNoList_UntilOneLoads()
    {
        var published = new HashSet<string>();
        var directory = new InternetProviderDirectory();
        var worker = new InternetProviderListWorker(directory, new FakeWeb(published), NullLogger<InternetProviderListWorker>.Instance);

        Assert.False(await worker.RefreshAsync(new DateTime(2026, 12, 31), default));
        Assert.Equal("HTTP 404", directory.LoadError);

        published.Add("2026-12");
        Assert.True(await worker.RefreshAsync(new DateTime(2026, 12, 31), default));
        Assert.Null(directory.LoadError);
    }

    [Fact]
    public async Task GetAllUsers_ShowsProviderOfLastSuccessfulSignInInTheSameOffice()
    {
        await using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
            new FakeTenant(), new SiteAdmin());
        context.Users.AddRange(
            new User { FullName = "דנה", Email = "dana@test.com", TenantId = "office-a" },
            new User { FullName = "דנה", Email = "dana@test.com", TenantId = "office-b" });
        context.LoginAttempts.AddRange(
            SignIn("office-a", "dana@test.com", OtherAddress, daysAgo: 2),
            SignIn("office-a", "Dana@Test.com", BezeqAddress, daysAgo: 1),
            SignIn("office-a", "dana@test.com", OtherAddress, daysAgo: 0, LoginAttemptOutcome.InvalidCredentials),
            SignIn("office-b", "dana@test.com", BezeqAddress, daysAgo: 100));
        await context.SaveChangesAsync();

        var users = await new UserDirectoryService(context, LoadedDirectory()).GetAllUsersAsync();

        Assert.Equal(["בזק בינלאומי", null], users.Select(u => u.InternetProvider));
    }

    private static LoginAttempt SignIn(
        string tenantId, string email, string address, int daysAgo, LoginAttemptOutcome outcome = LoginAttemptOutcome.Success) => new()
    {
        TenantId = tenantId, Email = email, IpAddress = address, Outcome = outcome, AttemptedAt = DateTime.UtcNow.AddDays(-daysAgo)
    };

    private sealed class FakeTenant : ICurrentTenantProvider
    {
        public string TenantId => "office-a";
    }

    private sealed class SiteAdmin : ICurrentUserProvider
    {
        public int? UserId => 1;
        public bool IsAdmin => false;
        public bool IsSiteAdmin => true;
        public bool IsAdminOrAbove => true;
    }

    private sealed class FakeWeb(HashSet<string> publishedMonths, bool broken = false) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> RequestedMonths { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var month = request.RequestUri!.AbsolutePath["/free/dbip-asn-lite-".Length..][..7];
            Assert.NotEmpty(request.Headers.UserAgent);
            RequestedMonths.Add(month);
            if (!publishedMonths.Contains(month)) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            using var body = new MemoryStream();
            using (var gzip = new GZipStream(body, CompressionMode.Compress))
            {
                if (broken) gzip.Write(new byte[5000]);
                else OpenList().CopyTo(gzip);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body.ToArray()) });
        }
    }
}
