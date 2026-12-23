using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Auth;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Interfaces;
using MyBackendApi.Services.Tenancy;
using Xunit;

namespace MyBackendApi.Tests;

public class InvitationServiceTests
{
    private sealed class FakeTenantProvider(string tenantId) : ICurrentTenantProvider
    {
        public string TenantId => tenantId;
    }

    private sealed class FakeUser : ICurrentUserProvider
    {
        public int? UserId => null;
        public bool IsAdmin => false;
        public bool IsSiteAdmin => false;
        public bool IsAdminOrAbove => false;
    }

    private sealed class FakeEmailSender : IInvitationEmailSender
    {
        public bool Succeeds { get; set; } = true;
        public string LastToken { get; private set; } = "";

        public Task<bool> SendAsync(string toEmail, string invitedByName, string rawToken, DateTime expiresAt, CancellationToken ct = default)
        {
            LastToken = rawToken;
            return Task.FromResult(Succeeds);
        }
    }

    private const string Cohen = "cohen-law";
    private const string Levi = "levi-law";
    private const string Password = "long-enough-password";

    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly FakeEmailSender _email = new();
    private readonly int _cohenManager;
    private readonly int _leviManager;

    public InvitationServiceTests()
    {
        _cohenManager = SeedUser(Cohen, "manager@cohen-law.co.il");
        _leviManager = SeedUser(Levi, "manager@levi-law.co.il");
    }

    private AppDbContext Context(string tenantId) => new(
        new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_dbName).Options,
        new FakeTenantProvider(tenantId), new FakeUser());

    private int SeedUser(string tenantId, string email)
    {
        using var context = Context(tenantId);
        var user = new User { FullName = "Manager", Email = email, PasswordHash = "x", Role = UserRole.Admin, TenantId = tenantId };
        context.Users.Add(user);
        context.SaveChanges();
        return user.Id;
    }

    private async Task<string> InviteAsync(string tenantId, int managerId, string email)
    {
        await using var context = Context(tenantId);
        await new InvitationService(context, _email).InviteAsync(managerId, email);
        return _email.LastToken;
    }

    // default-tenant ב-header: מי שמקבל הזמנה פותח אותה בדרך כלל במחשב חדש
    private async Task AcceptAsync(string token)
    {
        await using var context = Context("default-tenant");
        await new InvitationService(context, _email).AcceptAsync(new AcceptInvitationRequestDto(token, "Dana", Password));
    }

    private async Task<User?> FindUserAsync(string email)
    {
        await using var context = Context(Cohen);
        return await context.Users.IgnoreQueryFilters().SingleOrDefaultAsync(u => u.Email == email);
    }

    [Theory]
    [InlineData("dana@cohen-law.co.il")]
    [InlineData("dana@gmail.com")]
    public async Task AcceptedInvitation_CreatesRegularUser_InTheInvitingOffice(string email)
    {
        await AcceptAsync(await InviteAsync(Cohen, _cohenManager, email));

        var user = await FindUserAsync(email);
        Assert.Equal(Cohen, user!.TenantId);
        Assert.Equal(UserRole.User, user.Role);
    }

    [Fact]
    public async Task Invite_AddressOnAnotherOfficesDomain_IsRejected()
    {
        await Assert.ThrowsAsync<InvitationNotAllowedException>(() => InviteAsync(Cohen, _cohenManager, "dana@levi-law.co.il"));
    }

    [Fact]
    public async Task Invite_SharedDomainUsedByAnotherOffice_IsAllowed()
    {
        SeedUser(Levi, "someone@gmail.com");

        await InviteAsync(Cohen, _cohenManager, "dana@gmail.com");
    }

    [Fact]
    public async Task Invite_AddressAlreadyInAnotherOffice_IsRejected()
    {
        SeedUser(Levi, "dana@gmail.com");

        await Assert.ThrowsAsync<InvitationNotAllowedException>(() => InviteAsync(Cohen, _cohenManager, "dana@gmail.com"));
    }

    [Fact]
    public async Task Token_WorksOnce()
    {
        var token = await InviteAsync(Cohen, _cohenManager, "dana@gmail.com");
        await AcceptAsync(token);

        await Assert.ThrowsAsync<InvalidOrExpiredInvitationException>(() => AcceptAsync(token));
    }

    [Fact]
    public async Task SecondInvitation_ReplacesTheFirst()
    {
        var first = await InviteAsync(Cohen, _cohenManager, "dana@gmail.com");
        var second = await InviteAsync(Cohen, _cohenManager, "dana@gmail.com");

        await Assert.ThrowsAsync<InvalidOrExpiredInvitationException>(() => AcceptAsync(first));
        await AcceptAsync(second);
    }

    [Fact]
    public async Task ExpiredInvitation_IsRejected()
    {
        var token = await InviteAsync(Cohen, _cohenManager, "dana@gmail.com");
        await using (var context = Context(Cohen))
        {
            (await context.Invitations.SingleAsync()).ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            await context.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<InvalidOrExpiredInvitationException>(() => AcceptAsync(token));
    }

    [Fact]
    public async Task TwoOfficesInviteTheSameAddress_OnlyTheFirstAcceptedWins()
    {
        var cohenToken = await InviteAsync(Cohen, _cohenManager, "dana@gmail.com");
        var leviToken = await InviteAsync(Levi, _leviManager, "dana@gmail.com");
        await AcceptAsync(leviToken);

        await Assert.ThrowsAsync<EmailAlreadyExistsException>(() => AcceptAsync(cohenToken));
        Assert.Equal(Levi, (await FindUserAsync("dana@gmail.com"))!.TenantId);
    }

    [Fact]
    public async Task Manager_SeesAndCancelsOnlyOwnInvitations()
    {
        var token = await InviteAsync(Cohen, _cohenManager, "dana@gmail.com");

        await using (var levi = Context(Levi))
        {
            var service = new InvitationService(levi, _email);
            Assert.Empty(await service.GetPendingAsync());
            var id = await levi.Invitations.IgnoreQueryFilters().Select(i => i.Id).SingleAsync();
            await service.CancelAsync(id);
        }

        await using var cohen = Context(Cohen);
        var own = new InvitationService(cohen, _email);
        var pending = Assert.Single(await own.GetPendingAsync());
        await own.CancelAsync(pending.Id);
        await Assert.ThrowsAsync<InvalidOrExpiredInvitationException>(() => AcceptAsync(token));
    }

    [Fact]
    public async Task FailedEmail_LeavesNoInvitation()
    {
        _email.Succeeds = false;

        await Assert.ThrowsAsync<InvitationEmailNotSentException>(() => InviteAsync(Cohen, _cohenManager, "dana@gmail.com"));

        await using var context = Context(Cohen);
        Assert.Empty(await context.Invitations.ToListAsync());
    }
}
