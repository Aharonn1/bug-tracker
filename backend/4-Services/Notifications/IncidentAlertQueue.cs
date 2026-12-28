using System.Threading.Channels;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Core;

namespace MyBackendApi.Services.Notifications;

// Known = תקלה מוכרת ופתוחה, שההתראה עליה היא רק על זינוק
public enum IncidentAlertKind { New, Reopened, Known }

public record IncidentAlert(
    long IncidentId,
    string TenantId,
    string ErrorCode,
    string ErrorMessage,
    string? CaseNumber,
    // זהה לאותה תקלה בכל המשרדים
    string Fingerprint,
    DateTime OccurredAt,
    IncidentAlertKind Kind,
    IncidentSpike? Spike = null)
{
    public static IncidentAlert From(SystemErrorIncident incident, IncidentAlertKind kind, IncidentSpike? spike = null) => new(
        incident.IncidentId, incident.TenantId, incident.ErrorCode, incident.ErrorMessage,
        incident.CaseNumber, incident.ErrorFingerprintHash, incident.LastSeenAt, kind, spike);
}

// התראות שמחכות למייל המסכם הבא (ראו IncidentAlertWorker). בזיכרון בלבד:
// התקלה עצמה כבר שמורה ב-DB ומוצגת במסך, כאן ממתין רק המייל עליה
public class IncidentAlertQueue
{
    private readonly Channel<IncidentAlert> _alerts = Channel.CreateUnbounded<IncidentAlert>();

    public void Add(IncidentAlert alert) => _alerts.Writer.TryWrite(alert);

    public ValueTask<bool> WaitForAlertAsync(CancellationToken ct) => _alerts.Reader.WaitToReadAsync(ct);

    public List<IncidentAlert> TakeAll()
    {
        var taken = new List<IncidentAlert>();
        while (_alerts.Reader.TryRead(out var alert)) taken.Add(alert);
        return taken;
    }
}
