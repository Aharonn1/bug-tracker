namespace MyBackendApi.Services.Core;

// זינוק: תקלה מוכרת שמדווחת השעה הרבה יותר מהרגיל שלה ביממה שלפני
public record IncidentSpike(int CountThisHour, double UsualPerHour)
{
    // מתחת לזה גם קפיצה של פי 10 (מ-1 ל-10) היא רעש
    public const int MinOccurrences = 20;
    private const int Factor = 5;
    public static readonly TimeSpan BaselineWindow = TimeSpan.FromHours(24);
    // זינוק שנמשך שעות הוא אירוע אחד, לא מייל בכל שעה
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromHours(24);

    public static DateTime HourOf(DateTime time) => time.AddTicks(-(time.Ticks % TimeSpan.TicksPerHour));

    public static IncidentSpike? Detect(int countThisHour, int previousDayCount)
    {
        var usualPerHour = previousDayCount / BaselineWindow.TotalHours;
        return countThisHour >= MinOccurrences && countThisHour >= Factor * usualPerHour
            ? new IncidentSpike(countThisHour, usualPerHour)
            : null;
    }
}
