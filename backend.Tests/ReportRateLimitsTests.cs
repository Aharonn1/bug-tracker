using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using MyBackendApi.Middleware;
using Xunit;

namespace MyBackendApi.Tests;

public class ReportRateLimitsTests
{
    private static HttpContext Report(int? userId = null, string? office = null, string headerOffice = "x")
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new EnableRateLimitingAttribute("ingest")), null));
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");
        context.Request.Headers["X-Tenant-Id"] = headerOffice;
        if (userId is not null)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, $"{userId}"), new Claim("tenantId", office!)], "jwt"));
        }
        return context;
    }

    [Fact]
    public void LargeOffice_OnOneAddress_IsNotBlocked_ButOneNoisyUserIs()
    {
        using var limiter = ReportRateLimits.CreateSignedInLimiter();

        for (var i = 0; i < 500; i++) limiter.AttemptAcquire(Report(1, "cohen"));

        Assert.False(limiter.AttemptAcquire(Report(1, "cohen")).IsAcquired);
        // הדפדפן שנתקע ניצל 30 מתוך 300 של המשרד, אז נשאר מקום לכל השאר
        for (var user = 2; user <= 271; user++)
        {
            Assert.True(limiter.AttemptAcquire(Report(user, "cohen")).IsAcquired);
        }
        Assert.False(limiter.AttemptAcquire(Report(272, "cohen")).IsAcquired);
        Assert.True(limiter.AttemptAcquire(Report(900, "levi")).IsAcquired);
    }

    [Fact]
    public void AnonymousReports_NeverTouchAnOfficeQuota()
    {
        using var limiter = ReportRateLimits.CreateSignedInLimiter();

        for (var i = 0; i < 1000; i++) limiter.AttemptAcquire(Report(headerOffice: "cohen"));

        Assert.True(limiter.AttemptAcquire(Report(1, "cohen")).IsAcquired);
    }

    [Fact]
    public void AnonymousReports_AreLimitedByAddress_WhateverOfficeTheyClaim()
    {
        var first = ReportRateLimits.AnonymousPolicy(Report(headerOffice: "cohen"));
        var second = ReportRateLimits.AnonymousPolicy(Report(headerOffice: "made-up"));

        Assert.Equal("10.0.0.1", first.PartitionKey);
        Assert.Equal(first.PartitionKey, second.PartitionKey);
    }
}
