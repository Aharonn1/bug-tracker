namespace MyBackendApi.Models.DTOs.AiUpdates;

public record ClaudeCodeDigestItemDto(string Name, string Description);

public record ClaudeCodeDigestDto(
    string WeekSlug,
    string DateRangeText,
    IReadOnlyList<ClaudeCodeDigestItemDto> Items,
    string SourceUrl,
    DateTime DetectedAt);
