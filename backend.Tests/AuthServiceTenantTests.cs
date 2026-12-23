using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MyBackendApi.Data;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.DTOs.Auth;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Diagnostics;
using MyBackendApi.Services.Tenancy;
using Xunit;

namespace MyBackendApi.Tests;

public class AuthServiceTenantTests
{
    private sealed class FakeTenantProvider(string tenantId) : ICurrentTenantProvider
    {
        public string TenantId => tenantId;
    }

    private sealed class AnonymousUser : ICurrentUserProvider
    {
        public int? UserId => null;
        public bool IsAdmin => false;
        public bool IsSiteAdmin => false;
        public bool IsAdminOrAbove => false;
    }

    private const string Email = "worker@test.com";
    private readonly string _dbName = Guid.NewGuid().ToString();

    private AppDbContext CreateContext(string headerTenant = "default-tenant") => new(
        new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_dbName).Options,
        new FakeTenantProvider(headerTenant),
        new AnonymousUser());

    private static AuthService CreateService(AppDbContext context) => new(
        context,
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SecretKey"] = "unit-test-signing-key-not-a-real-secret",
        }).Build(),
        new DbOutageLog(),
        new HttpContextAccessor(),
        NullLogger<AuthService>.Instance);

    private async Task SeedAsync(string tenantId, string password)
    {
        await using var context = CreateContext();
        var user = new User { FullName = "Worker", Email = Email, TenantId = tenantId };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
        context.Users.Add(user);
        await context.SaveChangesAsync();
    }

    private async Task<string> LoginAsync(string password, string headerTenant = "default-tenant")
    {
        await using var context = CreateContext(headerTenant);
        var result = await CreateService(context).LoginAsync(new LoginRequestDto(Email, password));
        return result.User.TenantId;
    }

    [Fact]
    public async Task Login_FindsTheOfficeByEmail_WhateverTheHeaderSays()
    {
        await SeedAsync("cohen-gold-law", "right-password");

        Assert.Equal("cohen-gold-law", await LoginAsync("right-password"));

        await using var context = CreateContext();
        Assert.Equal("cohen-gold-law", (await context.LoginAttempts.SingleAsync()).TenantId);
    }

    [Fact]
    public async Task Login_SameEmailInTwoOffices_PasswordDecides()
    {
        await SeedAsync("cohen-gold-law", "cohen-password");
        await SeedAsync("ben-ami-legal", "ben-ami-password");

        Assert.Equal("ben-ami-legal", await LoginAsync("ben-ami-password", "cohen-gold-law"));
    }

    [Fact]
    public async Task Login_SameEmailAndPassword_PrefersRememberedOffice_ThenRefusesToGuess()
    {
        await SeedAsync("cohen-gold-law", "same-password");
        await SeedAsync("ben-ami-legal", "same-password");

        Assert.Equal("ben-ami-legal", await LoginAsync("same-password", "ben-ami-legal"));
        await Assert.ThrowsAsync<AmbiguousTenantException>(() => LoginAsync("same-password"));
    }

    [Fact]
    public async Task Login_SameEmailAndPassword_KeepsMainOfficeAsBefore()
    {
        await SeedAsync("cohen-gold-law", "same-password");
        await SeedAsync("default-tenant", "same-password");

        Assert.Equal("default-tenant", await LoginAsync("same-password", "mizrahi-partners"));
    }

    [Fact]
    public async Task Login_UnknownEmailAndWrongPassword_ReturnTheSameError()
    {
        var unknown = await Assert.ThrowsAsync<InvalidCredentialsException>(() => LoginAsync("whatever"));
        await SeedAsync("cohen-gold-law", "right-password");
        var wrong = await Assert.ThrowsAsync<InvalidCredentialsException>(() => LoginAsync("whatever"));

        Assert.Equal(unknown.Message, wrong.Message);
    }

    [Fact]
    public async Task Login_LocksAfterFiveFailures_AcrossAllAccountsOfTheEmail()
    {
        await SeedAsync("cohen-gold-law", "cohen-password");
        await SeedAsync("ben-ami-legal", "ben-ami-password");

        for (var i = 0; i < 4; i++)
        {
            await Assert.ThrowsAsync<InvalidCredentialsException>(() => LoginAsync("wrong"));
        }
        await Assert.ThrowsAsync<AccountLockedException>(() => LoginAsync("wrong"));

        await Assert.ThrowsAsync<AccountLockedException>(() => LoginAsync("cohen-password"));
        await Assert.ThrowsAsync<AccountLockedException>(() => LoginAsync("ben-ami-password"));
    }

    [Fact]
    public async Task Register_EmailOfAnotherOffice_IsRejected()
    {
        await SeedAsync("cohen-gold-law", "right-password");
        await using var context = CreateContext();

        await Assert.ThrowsAsync<EmailAlreadyExistsException>(() =>
            CreateService(context).RegisterAsync(new RegisterRequestDto("New", Email, "long-enough-password")));
    }

    [Fact]
    public async Task ForgotPassword_WorksForAnyOffice()
    {
        await SeedAsync("cohen-gold-law", "right-password");
        await using var context = CreateContext();

        await CreateService(context).ForgotPasswordAsync(new ForgotPasswordRequestDto(Email));

        Assert.Equal(1, await context.PasswordResetTokens.IgnoreQueryFilters().CountAsync());
    }
}
