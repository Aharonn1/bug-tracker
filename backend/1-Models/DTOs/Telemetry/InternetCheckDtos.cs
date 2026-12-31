using System.ComponentModel.DataAnnotations;

namespace MyBackendApi.Models.DTOs.Telemetry;

// הדוח המלא של המסך "האינטרנט שלי", מהמסך עצמו או מהבדיקה האוטומטית
public record SaveInternetReportDto(
    [Required, StringLength(200)] string Verdict,
    bool Automatic,
    [Range(0, 100_000)] double? LatencyMs,
    [Range(0, 100_000)] double? ExternalLatencyMs,
    [Range(0, 100)] int PingAttempts,
    [Range(0, 100)] int PingFailures,
    [Range(0, 100_000)] double? DownloadMbps,
    [Range(0, 100_000)] double? UploadMbps,
    [StringLength(20)] string? GatewayStatus
);

public record InternetReportDto(
    long Id,
    DateTime CheckedAt,
    string? UserName,
    string? Provider,
    string Verdict,
    bool Automatic,
    double? LatencyMs,
    double? ExternalLatencyMs,
    int PingAttempts,
    int PingFailures,
    double? DownloadMbps,
    double? UploadMbps,
    string? GatewayStatus
);

// עמיתים מאותו משרד ומאותו ספק שנבדקו בשעה האחרונה
public record OfficeInternetNowDto(int ColleaguesChecked, int ColleaguesWithProblem);

public record OfficeInternetHistoryDto(
    int UsersChecked,
    int UsersWithProblem,
    double? AverageLatencyMs,
    double? AverageDownloadMbps,
    double? AverageUploadMbps,
    IReadOnlyList<InternetHourDto> Hours,
    IReadOnlyList<InternetReportDto> Reports
);

// שעה אחת ביום אחד, ב-UTC. הדפדפן ממיר לשעון המקומי
public record InternetHourDto(DateTime Hour, int Checks, int ClientProblems, int ServerProblems);
