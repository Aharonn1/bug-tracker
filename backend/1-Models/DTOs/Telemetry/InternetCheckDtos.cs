using System.ComponentModel.DataAnnotations;

namespace MyBackendApi.Models.DTOs.Telemetry;

public record SpeedCheckDto(
    [Range(0, 100_000)] double? DownloadMbps,
    [Range(0, 100_000)] double? UploadMbps
);

// עמיתים מאותו משרד ומאותו ספק שנבדקו בשעה האחרונה
public record OfficeInternetNowDto(int ColleaguesChecked, int ColleaguesWithProblem);

public record OfficeInternetHistoryDto(
    int UsersChecked,
    int UsersWithProblem,
    double? AverageLatencyMs,
    double? AverageDownloadMbps,
    double? AverageUploadMbps,
    IReadOnlyList<InternetHourDto> Hours
);

// שעה אחת ביום אחד, ב-UTC. הדפדפן ממיר לשעון המקומי
public record InternetHourDto(DateTime Hour, int Checks, int ClientProblems, int ServerProblems);
