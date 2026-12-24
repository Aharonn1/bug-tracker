namespace MyBackendApi.Models.DTOs.Telemetry;

// שלב אחד במעקב אחרי פעולה. Kind: request / database / dependency / exception / log
public record TraceEventDto(
    DateTimeOffset At,
    string Kind,
    string Title,
    string? Detail,
    bool Success,
    double? DurationMs);
