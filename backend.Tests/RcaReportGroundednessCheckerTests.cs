using MyBackendApi.Services.Agent;
using Xunit;

namespace MyBackendApi.Tests;

// RcaReportGroundednessChecker היא לוגיקה טהורה (regex + השוואת-מחרוזות) -
// בלי HTTP/DI/מוקים, בדיוק כמו שלוגיקה דטרמיניסטית כזו צריכה להיבדק
public class RcaReportGroundednessCheckerTests
{
    private const string ProvidedLink = "https://github.com/Aharonn1/bug-tracker/blob/main/backend/4-Services/Agent/RcaAgentService.cs#L94";
    private const string DifferentLink = "https://github.com/Aharonn1/bug-tracker/blob/main/backend/4-Services/Agent/RcaAgentService.cs#L999";

    [Fact]
    public void ReportCitesExactProvidedLink_ReturnsNull()
    {
        var report = $"### מיקום בקוד\n[{ProvidedLink}]({ProvidedLink})\n\nהניתוח ממשיך כאן.";

        var warning = RcaReportGroundednessChecker.CheckCodeLocationCitation(report, ProvidedLink);

        Assert.Null(warning);
    }

    [Fact]
    public void ReportCitesDifferentGithubLinkThanProvided_ReturnsWarning()
    {
        var report = $"### מיקום בקוד\n{DifferentLink}\n\nהניתוח ממשיך כאן.";

        var warning = RcaReportGroundednessChecker.CheckCodeLocationCitation(report, ProvidedLink);

        Assert.NotNull(warning);
        Assert.Contains(ProvidedLink, warning);
        Assert.Contains(DifferentLink, warning);
    }

    [Fact]
    public void NoLinkWasProvided_ButReportInventsOne_ReturnsWarning()
    {
        var report = $"### מיקום בקוד\n{DifferentLink}\n\nהניתוח ממשיך כאן.";

        var warning = RcaReportGroundednessChecker.CheckCodeLocationCitation(report, null);

        Assert.NotNull(warning);
        Assert.Contains(DifferentLink, warning);
    }

    [Fact]
    public void NoLinkWasProvided_AndReportCorrectlyContainsNone_ReturnsNull()
    {
        var report = "לא סופק מיקום-קוד מאומת עבור תקרית זו. הניתוח מבוסס על התיאור בלבד.";

        var warning = RcaReportGroundednessChecker.CheckCodeLocationCitation(report, null);

        Assert.Null(warning);
    }

    [Fact]
    public void LinkWasProvided_ButReportOmitsItEntirely_ReturnsNull()
    {
        // ראו ההערה ב-RcaReportGroundednessChecker.CheckCodeLocationCitation -
        // זו לא בהכרח תקלה (למשל כשהבעיה "כבר נפתרה בקוד הנוכחי" והסוכן
        // בכוונה מדלג על סעיף הצעות-התיקון/מיקום-הקוד) - לכן אין אזהרה
        var report = "נראה שהבעיה כבר נפתרה בקוד הנוכחי. לא מוצגות הצעות תיקון.";

        var warning = RcaReportGroundednessChecker.CheckCodeLocationCitation(report, ProvidedLink);

        Assert.Null(warning);
    }
}
