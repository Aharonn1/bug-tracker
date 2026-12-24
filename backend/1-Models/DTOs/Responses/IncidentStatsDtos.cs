namespace MyBackendApi.Models.DTOs.Responses;

// המפתח ב-SeverityCounts הוא הערך המספרי של IncidentSeverity (1-4)
public record IncidentStatsDto(
    int OpenCount,
    int OpenCriticalCount,
    IReadOnlyDictionary<int, int> SeverityCounts,
    IReadOnlyList<DailyIncidentCountDto> Daily);

// Day הוא תאריך UTC, כמו CreatedAt ששמור בטבלה
public record DailyIncidentCountDto(DateOnly Day, int Count);

public record OfficeIncidentSummaryDto(
    string TenantId,
    int TotalCount,
    int OpenCount,
    IReadOnlyDictionary<int, int> SeverityCounts);
