using MyBackendApi.Models.Entities;

namespace MyBackendApi.Services.Interfaces;

public interface IIncidentNotificationService
{
    Task NotifyIncidentOpenedAsync(SystemErrorIncident incident, bool reopened, CancellationToken ct = default);
}
