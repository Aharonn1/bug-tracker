using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using MyBackendApi.Controllers;
using MyBackendApi.Middleware;
using Xunit;

namespace MyBackendApi.Tests;

public class SignInRateLimitsTests
{
    private static HttpContext Request(params object[] metadata)
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(metadata), null));
        return context;
    }

    [Fact]
    public async Task HundredPeopleSigningInTogether_WaitTheirTurn_AndNobodyIsRejected()
    {
        // ה-metadata של ה-controller האמיתי, כדי שהבדיקה תיפול אם שם המדיניות ישתנה
        var signIn = Request(typeof(AuthController).GetCustomAttributes(true));
        using var limiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => SignInRateLimits.ConcurrencyPartition(ctx)!.Value);

        var people = Enumerable.Range(0, 100).Select(async _ =>
        {
            using var lease = await limiter.AcquireAsync(signIn);
            await Task.Delay(1);
            return lease.IsAcquired;
        });

        Assert.All(await Task.WhenAll(people), Assert.True);
    }

    [Fact]
    public void OtherRequests_AreNotInTheSignInQueue()
    {
        Assert.Null(SignInRateLimits.ConcurrencyPartition(Request()));
        Assert.Null(SignInRateLimits.ConcurrencyPartition(Request(new EnableRateLimitingAttribute("ingest"))));
    }
}
