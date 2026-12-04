using System.Text.RegularExpressions;

namespace MyBackendApi.Services.Agent;

public record ClaudeCodeDigestEntry(string WeekSlug, string DateRangeText, string BodyText, string SourceUrl);

// מפריד-לוגיקה-טהור (בלי HTTP/DB) כדי שאפשר לבדוק אותו ישירות בטסט מול
// טקסט-דוגמה קבוע, בלי להזדקק לרשת. דף "What's New" (code.claude.com)
// הוא Markdown שטוח עם ערך אחד לכל שבוע, מהחדש לישן - פורסר הזה מחלץ רק
// את הערך הראשון (העדכני ביותר)
public static class ClaudeCodeDigestParser
{
    private static readonly Regex EntryPattern = new(
        @"\*\*Week\s+\d+\*\*\s*\r?\n\r?\n(?<dateRange>[^\n]+)\r?\n\r?\n(?<body>.*?)\r?\n\r?\n\[Read the Week\s+\d+\s+digest[^\]]*\]\((?<url>https?://\S+?)\)",
        RegexOptions.Singleline);

    public static ClaudeCodeDigestEntry? ParseLatestEntry(string markdown)
    {
        var match = EntryPattern.Match(markdown);
        if (!match.Success) return null;

        var url = match.Groups["url"].Value.Trim();
        var weekSlug = ExtractWeekSlug(url);
        if (string.IsNullOrEmpty(weekSlug)) return null;

        return new ClaudeCodeDigestEntry(
            WeekSlug: weekSlug,
            DateRangeText: match.Groups["dateRange"].Value.Trim(),
            BodyText: CleanMarkdown(match.Groups["body"].Value),
            SourceUrl: url);
    }

    private static string? ExtractWeekSlug(string url)
    {
        var idx = url.LastIndexOf('/');
        return idx >= 0 && idx < url.Length - 1 ? url[(idx + 1)..] : null;
    }

    private static string CleanMarkdown(string text) =>
        text.Replace("**", "").Replace("`", "").Trim();
}
