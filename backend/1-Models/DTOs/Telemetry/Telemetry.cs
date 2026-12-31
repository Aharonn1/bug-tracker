namespace MyBackendApi.Models.DTOs.Telemetry;

public record ClientTelemetryProbeDto(
    string TenantId,
    string? StationId,
    double LatencyMs,
    string? EffectiveConnectionType,
    double? DownlinkSpeedMbps,
    double ExecutionLagMs,
    double? FrameJankMs,
    int? HardwareConcurrency,
    double? DeviceMemoryGb,
    int PingAttempts,
    int PingFailures,
    string UserAgent,
    string CurrentUrl,
    // אותה מדידה מול Google, שלא קשור אלינו. null - דפדפן שעוד מריץ גרסה ישנה
    double? ExternalLatencyMs = null,
    int? ExternalPingFailures = null
);

public record TelemetryDiagnosticReport(
    string StatusColor,
    string SummaryTitle,
    string ActionableRecommendation,
    bool IsIssueLocalToClient,
    bool IsFixableByRestart
);