using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Core;

namespace MyBackendApi.Services.Interfaces;

public interface IIncidentNotificationService
{
    Task NotifyIncidentOpenedAsync(SystemErrorIncident incident, bool reopened, CancellationToken ct = default);
    Task NotifyIncidentSpikeAsync(SystemErrorIncident incident, IncidentSpike spike, CancellationToken ct = default);
}
