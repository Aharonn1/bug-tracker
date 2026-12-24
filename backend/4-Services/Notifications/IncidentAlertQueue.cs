using System.Threading.Channels;
using MyBackendApi.Models.Entities;

namespace MyBackendApi.Services.Notifications;

public record IncidentAlert(
    long IncidentId,
    string TenantId,
    string ErrorCode,
    string ErrorMessage,
    string? CaseNumber,
    DateTime OccurredAt,
    bool Reopened)
{
    public static IncidentAlert From(SystemErrorIncident incident, bool reopened) => new(
        incident.IncidentId, incident.TenantId, incident.ErrorCode, incident.ErrorMessage,
        incident.CaseNumber, incident.LastSeenAt, reopened);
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
