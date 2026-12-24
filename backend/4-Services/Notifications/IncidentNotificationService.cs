using System.Text.RegularExpressions;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Interfaces;

namespace MyBackendApi.Services.Notifications;

// לא שולח בעצמו: רק מוסיף למייל המסכם הבא, ש-IncidentAlertWorker שולח
public class IncidentNotificationService(
    IncidentAlertQueue alertQueue,
    ILogger<IncidentNotificationService> logger) : IIncidentNotificationService
{
    // משרדי הבדיקה מ-scripts/test-offices, שהתקלות שלהם מדומות
    public static bool IsTestOffice(string tenantId) => Regex.IsMatch(tenantId, @"^test-office-[0-9]{3}\z");

    public Task NotifyIncidentOpenedAsync(SystemErrorIncident incident, bool reopened, CancellationToken ct = default) =>
        AddAsync(incident, IncidentAlert.From(incident, reopened ? IncidentAlertKind.Reopened : IncidentAlertKind.New));

    public Task NotifyIncidentSpikeAsync(SystemErrorIncident incident, IncidentSpike spike, CancellationToken ct = default) =>
        AddAsync(incident, IncidentAlert.From(incident, IncidentAlertKind.Known, spike));

    private Task AddAsync(SystemErrorIncident incident, IncidentAlert alert)
    {
        if (IsTestOffice(incident.TenantId))
        {
            logger.LogInformation("תקרית {IncidentId} שייכת למשרד בדיקה - לא נשלחת התראה", incident.IncidentId);
            return Task.CompletedTask;
        }

        alertQueue.Add(alert);
        return Task.CompletedTask;
    }
}
