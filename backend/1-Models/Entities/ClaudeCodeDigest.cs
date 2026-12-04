using System.ComponentModel.DataAnnotations.Schema;

namespace MyBackendApi.Models.Entities;

// תיעוד-שבוע אחד מדף "What's New" הרשמי של Claude Code (code.claude.com) -
// נוצרת שורה חדשה רק כשמתגלה WeekSlug שעוד לא נראה, לא בכל בדיקה יומית.
// לא יורש מ-AuditableEntity בכוונה - בדיוק כמו AzureHealthNarrative:
// זהו מידע חוצה-דיירים (לא נתון-לקוח), הגישה מוגבלת ברמת ה-Controller
// (SiteAdmin בלבד)
[Table("ClaudeCodeDigests")]
public class ClaudeCodeDigest
{
    public string WeekSlug { get; set; } = string.Empty;

    public string DateRangeText { get; set; } = string.Empty;

    public string BodyText { get; set; } = string.Empty;

    public string CriticalSummaryHe { get; set; } = string.Empty;

    public string SourceUrl { get; set; } = string.Empty;

    public DateTime DetectedAt { get; set; }
}
