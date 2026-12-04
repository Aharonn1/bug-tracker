using MyBackendApi.Services.Agent;
using Xunit;

namespace MyBackendApi.Tests;

// דגימה אמיתית (מקוצרת לשני שבועות) מ-https://code.claude.com/docs/en/whats-new.md -
// הפורסר צריך לחלץ רק את הערך הראשון (העדכני ביותר), לא את כולם
public class ClaudeCodeDigestParserTests
{
    private const string SampleMarkdown = """
        # What's new

        > A weekly digest of notable Claude Code features, with code snippets, demos, and context on why they matter.

        The weekly dev digest highlights the features most likely to change how you work. Each entry includes runnable code, a short demo, and a link to the full docs. For every bug fix and minor improvement, see the [changelog](https://code.claude.com/docs/en/changelog.md).

        **Week 37**

        September 7–11, 2026

        **`claude plugin eval`**: run your plugin against a suite of test cases, score the results, and compare against a no-plugin baseline. `claude plugin eval init` drafts the cases and graders for you.

        Also this week: pop any **Claude Code Desktop pane** out into its own window and dock it back later; the **`maxEffortLevel`** setting caps the effort level on every provider; and a page that **WebFetch** hasn't finished downloading within five minutes fails instead of hanging.

        [Read the Week 37 digest →](https://code.claude.com/docs/en/whats-new/2026-w37)

        **Week 36**

        August 31 – September 4, 2026

        **Claude Fable 5.1**: available in Claude Code with a 1M-token context window.

        Also this week: on Pro and Max plans, **computer use in the Desktop app** works in the background on macOS while you keep working.

        [Read the Week 36 digest →](https://code.claude.com/docs/en/whats-new/2026-w36)
        """;

    [Fact]
    public void ParseLatestEntry_ExtractsOnlyTheFirstWeek()
    {
        var entry = ClaudeCodeDigestParser.ParseLatestEntry(SampleMarkdown);

        Assert.NotNull(entry);
        Assert.Equal("2026-w37", entry!.WeekSlug);
        Assert.Equal("September 7–11, 2026", entry.DateRangeText);
        Assert.Equal("https://code.claude.com/docs/en/whats-new/2026-w37", entry.SourceUrl);
        Assert.DoesNotContain("Week 36", entry.BodyText);
    }

    [Fact]
    public void ParseLatestEntry_StripsMarkdownEmphasisFromBody()
    {
        var entry = ClaudeCodeDigestParser.ParseLatestEntry(SampleMarkdown);

        Assert.NotNull(entry);
        Assert.Contains("claude plugin eval", entry!.BodyText);
        Assert.DoesNotContain("**", entry.BodyText);
        Assert.DoesNotContain("`", entry.BodyText);
    }

    [Fact]
    public void ParseLatestEntry_ReturnsNullWhenFormatDoesNotMatch()
    {
        var entry = ClaudeCodeDigestParser.ParseLatestEntry("<html>completely different page structure</html>");

        Assert.Null(entry);
    }
}
