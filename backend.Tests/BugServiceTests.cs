using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Tenancy;
using Xunit;

namespace MyBackendApi.Tests;

public class BugServiceTests
{
    private sealed class FakeTenantProvider : ICurrentTenantProvider
    {
        public string TenantId => "office-1";
    }

    private sealed class FakeUser(int id) : ICurrentUserProvider
    {
        public int? UserId => id;
        public bool IsAdmin => false;
        public bool IsSiteAdmin => false;
        public bool IsAdminOrAbove => false;
    }

    private readonly string _dbName = Guid.NewGuid().ToString();

    // הקשר חדש לכל בקשה, כמו בשרת
    private async Task<int> CreateAsync(Guid? requestId, int userId = 1)
    {
        var user = new FakeUser(userId);
        await using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_dbName).Options,
            new FakeTenantProvider(),
            user);
        var bug = await new BugService(context, user).CreateBugAsync(
            new CreateBugReportDto("כותרת", "תיאור", "מודול", IncidentSeverity.Medium, requestId));
        return bug.Id;
    }

    [Fact]
    public async Task ResentReport_ReturnsTheSameBug()
    {
        var requestId = Guid.NewGuid();

        Assert.Equal(await CreateAsync(requestId), await CreateAsync(requestId));
    }

    [Fact]
    public async Task SameTextInSeparateReports_CreatesSeparateBugs()
    {
        Assert.NotEqual(await CreateAsync(Guid.NewGuid()), await CreateAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task ReportsWithoutRequestId_AreNotMerged()
    {
        Assert.NotEqual(await CreateAsync(null), await CreateAsync(null));
    }

    [Fact]
    public async Task RequestIdOfAnotherUser_DoesNotReturnTheirBug()
    {
        var requestId = Guid.NewGuid();

        Assert.NotEqual(await CreateAsync(requestId, userId: 1), await CreateAsync(requestId, userId: 2));
    }
}
