using System.Text;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Core;

namespace MyBackendApi.Services.Notifications;

public record IncidentAlertEmail(string Subject, string Body)
{
    // המייל סופר את כל התקלות, ומפרט רק את החמורות והחדשות ביותר
    public const int MaxDetailedAlerts = 50;
    private const int MaxMessageLength = 200;
    private const int MaxOfficeNames = 10;

    public static IncidentAlertEmail Compose(
        IReadOnlyList<IncidentAlert> alerts, IReadOnlyDictionary<string, ErrorCatalog> catalogs)
    {
        IncidentSeverity SeverityOf(IncidentAlert a) =>
            catalogs.GetValueOrDefault(a.ErrorCode)?.SeverityLevel ?? IncidentSeverity.Medium;

        // תקלה חדשה שזינקה עוד לפני שהמייל יצא היא תקלה אחת במייל, לא שתיים
        alerts = alerts.GroupBy(a => a.IncidentId).Select(MergeSameIncident).ToList();

        return alerts.Count == 1
            ? ComposeSingle(alerts[0], SeverityOf(alerts[0]))
            : ComposeSummary(alerts, SeverityOf);
    }

    private static IncidentAlert MergeSameIncident(IEnumerable<IncidentAlert> alerts)
    {
        var all = alerts.OrderBy(a => a.OccurredAt).ToList();
        return all[^1] with
        {
            Kind = all.Min(a => a.Kind),
            Spike = all.LastOrDefault(a => a.Spike is not null)?.Spike,
        };
    }

    private static string DescribeSpike(IncidentSpike spike) =>
        $"{spike.CountThisHour} דיווחים או יותר בשעה אחת, לעומת ממוצע של {spike.UsualPerHour:0.#} לשעה ביממה שלפני";

    private static (string Subject, string Intro) DescribeKind(IncidentAlert alert) => alert.Kind switch
    {
        IncidentAlertKind.Reopened => ("תקלה שנפתרה חזרה", "תקלה שסומנה כפתורה חזרה ונפתחה מחדש:"),
        IncidentAlertKind.Known => ("זינוק בתקלה", "תקלה מוכרת מדווחת הרבה יותר מהרגיל:"),
        _ => ("תקרית חדשה", "תקרית חדשה התגלתה במערכת (לא הישנות של תקרית קיימת):"),
    };

    private static IncidentAlertEmail ComposeSingle(IncidentAlert alert, IncidentSeverity severity) => new(
        $"[{DescribeKind(alert).Subject}] {alert.ErrorCode} - {alert.TenantId}",
        $"""
        {DescribeKind(alert).Intro}{(alert.Spike is null ? "" : $"\n{DescribeSpike(alert.Spike)}")}

        לקוח/משרד: {alert.TenantId}
        קוד שגיאה: {alert.ErrorCode}
        חומרה: {severity}
        הודעה: {alert.ErrorMessage}
        מספר תיק: {alert.CaseNumber ?? "ללא"}
        זמן התרחשות: {alert.OccurredAt:yyyy-MM-dd HH:mm:ss} UTC
        מזהה תקרית: {alert.IncidentId}

        הודעה אוטומטית ממערכת ניטור התקלות.
        """);

    private static IncidentAlertEmail ComposeSummary(
        IReadOnlyList<IncidentAlert> alerts, Func<IncidentAlert, IncidentSeverity> severityOf)
    {
        var offices = alerts.GroupBy(a => a.TenantId).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).ToList();
        // אותה תקלה בכמה משרדים היא אירוע אחד: שורה אחת, ולא שורה לכל משרד
        var crossOffice = alerts.GroupBy(a => a.Fingerprint)
            .Where(g => g.Select(a => a.TenantId).Distinct().Count() > 1)
            .OrderByDescending(g => g.Count())
            .ToList();
        var single = alerts.Except(crossOffice.SelectMany(g => g)).ToList();
        var detailed = single
            .OrderByDescending(severityOf)
            .ThenByDescending(a => a.Spike is not null)
            .ThenByDescending(a => a.OccurredAt)
            .Take(MaxDetailedAlerts)
            .ToList();

        var body = new StringBuilder();
        body.AppendLine($"{alerts.Count} תקלות מאז המייל הקודם:");
        body.AppendLine($"- חדשות: {alerts.Count(a => a.Kind == IncidentAlertKind.New)}");
        body.AppendLine($"- סומנו כפתורות וחזרו: {alerts.Count(a => a.Kind == IncidentAlertKind.Reopened)}");
        body.AppendLine($"- זינקו בכמות הדיווחים: {alerts.Count(a => a.Spike is not null)}");
        body.AppendLine();
        body.AppendLine("לפי חומרה:");
        foreach (var group in alerts.GroupBy(severityOf).OrderByDescending(g => g.Key))
        {
            body.AppendLine($"- {group.Key}: {group.Count()}");
        }
        body.AppendLine();
        body.AppendLine("לפי משרד:");
        foreach (var office in offices)
        {
            body.AppendLine($"- {office.Key}: {office.Count()}");
        }
        body.AppendLine();
        if (crossOffice.Count > 0)
        {
            body.AppendLine("אותה תקלה בכמה משרדים (כנראה הבעיה אצלנו):");
            foreach (var fault in crossOffice)
            {
                var tenants = fault.Select(a => a.TenantId).Distinct().Order().ToList();
                body.AppendLine($"- {tenants.Count} משרדים | {severityOf(fault.First())} | {fault.First().ErrorCode} | {string.Join(", ", tenants.Take(MaxOfficeNames))}{(tenants.Count > MaxOfficeNames ? $" ועוד {tenants.Count - MaxOfficeNames}" : "")}");
                body.AppendLine($"  {Shorten(fault.First().ErrorMessage)}");
            }
            body.AppendLine();
        }
        if (detailed.Count > 0) body.AppendLine("פירוט, מהחמורה לקלה:");
        foreach (var alert in detailed)
        {
            body.AppendLine($"- #{alert.IncidentId} | {alert.TenantId} | {severityOf(alert)} | {alert.ErrorCode}{(alert.Kind == IncidentAlertKind.Reopened ? " | חזרה" : "")} | {alert.OccurredAt:yyyy-MM-dd HH:mm} UTC");
            body.AppendLine($"  {Shorten(alert.ErrorMessage)}");
            if (alert.Spike is not null) body.AppendLine($"  זינוק: {DescribeSpike(alert.Spike)}");
        }
        if (single.Count > detailed.Count)
        {
            body.AppendLine($"ועוד {single.Count - detailed.Count} תקלות שמופיעות באתר.");
        }
        body.AppendLine();
        body.Append("הודעה אוטומטית ממערכת ניטור התקלות.");

        var where = offices.Count == 1 ? offices[0].Key : $"{offices.Count} משרדים";
        return new IncidentAlertEmail($"[סיכום תקלות] {alerts.Count} תקלות - {where}", body.ToString());
    }

    private static string Shorten(string message)
    {
        var oneLine = message.ReplaceLineEndings(" ");
        return oneLine.Length <= MaxMessageLength ? oneLine : oneLine[..MaxMessageLength] + "...";
    }
}
