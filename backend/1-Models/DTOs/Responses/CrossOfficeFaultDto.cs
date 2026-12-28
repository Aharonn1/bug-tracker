namespace MyBackendApi.Models.DTOs.Responses;

// אותה תקלה (אותה חתימה) שפתוחה ופעילה בכמה משרדים
public record CrossOfficeFaultDto(
    string ErrorCode,
    string HebrewDescription,
    string ErrorMessage,
    int Severity,
    long LatestIncidentId,
    int OccurrencesCount,
    DateTime FirstSeenAt,
    DateTime LastSeenAt,
    IReadOnlyList<string> TenantIds);
