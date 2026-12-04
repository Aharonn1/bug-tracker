namespace MyBackendApi.Models.DTOs.AiUpdates;

public record ClaudeCodeDigestDto(
    string WeekSlug,
    string DateRangeText,
    string CriticalSummaryHe,
    string SourceUrl,
    DateTime DetectedAt);
