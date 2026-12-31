using MyBackendApi.Models.DTOs.Telemetry;
using MyBackendApi.Services.Core;
using Xunit;

namespace MyBackendApi.Tests;

public class TelemetryAnalysisServiceTests
{
    private readonly TelemetryAnalysisService _service = new();

    // מדדים תקינים לגמרי - בסיס שכל טסט משנה ממנו רק את מה שרלוונטי לו
    private static ClientTelemetryProbeDto HealthyBaseline => new(
        TenantId: "test-tenant",
        StationId: null,
        LatencyMs: 15,
        EffectiveConnectionType: "4g",
        DownlinkSpeedMbps: 10,
        ExecutionLagMs: 10,
        FrameJankMs: 16,
        HardwareConcurrency: 8,
        DeviceMemoryGb: 16,
        PingAttempts: 15,
        PingFailures: 0,
        UserAgent: "test",
        CurrentUrl: "http://test"
    );

    [Fact]
    public void AllMetricsHealthy_ReturnsGreen()
    {
        var result = _service.AnalyzeClientMetrics(HealthyBaseline);

        Assert.Equal("Green", result.StatusColor);
        Assert.False(result.IsIssueLocalToClient);
        Assert.False(result.IsFixableByRestart);
    }

    [Fact]
    public void PacketLoss_ReturnsRed_EvenWhenLatencyIsFine()
    {
        var dto = HealthyBaseline with { PingFailures = 3 };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Equal("Red", result.StatusColor);
        Assert.Contains("ניתוקים", result.SummaryTitle);
        Assert.False(result.IsFixableByRestart);
    }

    [Fact]
    public void PacketLoss_TakesPriorityOver_HighLatency()
    {
        // גם אם גם ה-latency גבוה, הודעת הניתוקים היא שאמורה לנצח (עדיפות #1 בקוד)
        var dto = HealthyBaseline with { PingFailures = 5, LatencyMs = 1500 };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Contains("ניתוקים", result.SummaryTitle);
    }

    [Fact]
    public void SinglePingFailure_IsNotTreatedAsDisconnection()
    {
        var result = _service.AnalyzeClientMetrics(HealthyBaseline with { PingFailures = 1 });

        Assert.Equal("Green", result.StatusColor);
    }

    [Theory]
    [InlineData(1001)]
    [InlineData(4000)]
    public void UnusableLatency_ReturnsRed(double latencyMs)
    {
        var dto = HealthyBaseline with { LatencyMs = latencyMs };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Equal("Red", result.StatusColor);
        Assert.False(result.IsFixableByRestart);
    }

    [Theory]
    [InlineData("4g", 60)]
    [InlineData("4g", 180)]
    [InlineData("3g", 300)]
    public void OrdinaryMobileConnection_ReturnsGreen(string connectionType, double latencyMs)
    {
        var dto = HealthyBaseline with { EffectiveConnectionType = connectionType, LatencyMs = latencyMs };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Equal("Green", result.StatusColor);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(1000)]
    public void SlowLatency_ReturnsYellow(double latencyMs)
    {
        var dto = HealthyBaseline with { LatencyMs = latencyMs };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Equal("Yellow", result.StatusColor);
        Assert.Contains("איטי כרגע", result.SummaryTitle);
    }

    [Fact]
    public void HighExecutionLag_ReturnsYellow_CpuOverload()
    {
        var dto = HealthyBaseline with { ExecutionLagMs = 200 };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Equal("Yellow", result.StatusColor);
        Assert.Contains("עומס כבד", result.SummaryTitle);
        Assert.True(result.IsFixableByRestart);
    }

    [Fact]
    public void HighFrameJank_ReturnsYellow_DisplayLag()
    {
        var dto = HealthyBaseline with { FrameJankMs = 150 };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Equal("Yellow", result.StatusColor);
        Assert.Contains("עיכוב בתצוגה", result.SummaryTitle);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void WeakCpuCoreCount_ReturnsYellow_NotFixableByRestart(int cores)
    {
        var dto = HealthyBaseline with { HardwareConcurrency = cores };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Equal("Yellow", result.StatusColor);
        Assert.Contains("חלשה מבחינה חומרתית", result.SummaryTitle);
        Assert.False(result.IsFixableByRestart);
    }

    [Fact]
    public void WeakDeviceMemory_ReturnsYellow_NotFixableByRestart()
    {
        var dto = HealthyBaseline with { DeviceMemoryGb = 2 };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Equal("Yellow", result.StatusColor);
        Assert.False(result.IsFixableByRestart);
    }

    [Fact]
    public void MissingOptionalMetrics_DoesNotThrow_AndReturnsGreen()
    {
        // דפדפנים כמו Safari לא תומכים ב-navigator.connection/deviceMemory,
        // אז השדות האופציונליים האלה יכולים להגיע כ-null בפועל
        var dto = HealthyBaseline with
        {
            EffectiveConnectionType = null,
            FrameJankMs = null,
            HardwareConcurrency = null,
            DeviceMemoryGb = null,
        };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Equal("Green", result.StatusColor);
    }

    [Theory]
    [InlineData(1500, 0, "Red")]
    [InlineData(60, 5, "Red")]
    [InlineData(500, 0, "Yellow")]
    public void SlowOnlyTowardsUs_IsOurFault_NotTheClientsInternet(double latencyMs, int pingFailures, string color)
    {
        var dto = HealthyBaseline with { LatencyMs = latencyMs, PingFailures = pingFailures, ExternalLatencyMs = 40, ExternalPingFailures = 0 };

        var result = _service.AnalyzeClientMetrics(dto);

        Assert.Equal(color, result.StatusColor);
        Assert.False(result.IsIssueLocalToClient);
        Assert.Contains("אצלנו", result.ActionableRecommendation);
    }

    [Theory]
    [InlineData(900.0, 0)]
    [InlineData(40.0, 1)]
    [InlineData(null, 3)]
    public void SlowTowardsGoogleToo_IsTheClientsInternet(double? externalLatencyMs, int externalPingFailures)
    {
        var dto = HealthyBaseline with { LatencyMs = 1500, ExternalLatencyMs = externalLatencyMs, ExternalPingFailures = externalPingFailures };

        Assert.True(_service.AnalyzeClientMetrics(dto).IsIssueLocalToClient);
    }
}
