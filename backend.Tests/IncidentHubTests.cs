using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using MyBackendApi.Models.Common;
using MyBackendApi.Services.Realtime;

namespace MyBackendApi.Tests;

public class IncidentHubTests
{
    [Theory]
    [InlineData(UserRole.User, "office-a")]
    [InlineData(UserRole.Admin, "office-a")]
    [InlineData(UserRole.SiteAdmin, IncidentHub.SiteAdminsGroup)]
    public async Task EachUserJoinsOneGroup_AndOnlySiteAdminGetsAllOffices(UserRole role, string expectedGroup)
    {
        var groups = new RecordingGroups();
        var hub = new IncidentHub { Context = new FakeContext(role, "office-a"), Groups = groups };

        await hub.OnConnectedAsync();

        Assert.Equal([expectedGroup], groups.Joined);
    }

    private sealed class RecordingGroups : IGroupManager
    {
        public List<string> Joined { get; } = [];

        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken ct = default)
        {
            Joined.Add(groupName);
            return Task.CompletedTask;
        }

        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeContext(UserRole role, string tenantId) : HubCallerContext
    {
        public override string ConnectionId => "c1";
        public override string? UserIdentifier => null;
        public override ClaimsPrincipal User { get; } = new(new ClaimsIdentity(
            [new Claim("tenantId", tenantId), new Claim(ClaimTypes.Role, role.ToString())], "test"));
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override IFeatureCollection Features { get; } = new FeatureCollection();
        public override CancellationToken ConnectionAborted => default;
        public override void Abort() { }
    }
}
