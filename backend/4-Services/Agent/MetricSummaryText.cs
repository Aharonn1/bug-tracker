using System.Globalization;
using MyBackendApi.Models.DTOs.Telemetry;

namespace MyBackendApi.Services.Agent;

// עזר משותף בין AzureHealthNarrativeService (חודשי) ל-AzureLiveHealthNarrativeService
// (24 שעות חי) - ממוצע/מקסימום בקוד, לא סדרת-זמן גולמית נשלחת ל-AI: פחות
// טוקנים, ומודל שפה לא אמין לחישוב מדויק על רשימות ארוכות של מספרים בכל מקרה
public static class MetricSummaryText
{
    public static string DescribeTotal(string label, IReadOnlyList<MetricPointDto> points)
    {
        var values = points.Where(p => p.Value.HasValue).Select(p => p.Value!.Value).ToList();
        if (values.Count == 0) return $"{label}: אין נתונים לחלון הזמן הזה";
        return $"{label}: סה\"כ {values.Sum().ToString("0", CultureInfo.InvariantCulture)}, " +
               $"שיא {values.Max().ToString("0", CultureInfo.InvariantCulture)} ב-5 דקות";
    }

    public static string DescribeMetric(string label, IReadOnlyList<MetricPointDto>? points, string unit)
    {
        var values = points?.Where(p => p.Value.HasValue).Select(p => p.Value!.Value).ToList();
        if (values is null || values.Count == 0) return $"{label}: אין נתונים לחלון הזמן הזה";
        return $"{label}: ממוצע {values.Average().ToString("0.#", CultureInfo.InvariantCulture)}{unit}, " +
               $"מקסימום {values.Max().ToString("0.#", CultureInfo.InvariantCulture)}{unit} " +
               $"(מתוך {values.Count} מדידות)";
    }
}
