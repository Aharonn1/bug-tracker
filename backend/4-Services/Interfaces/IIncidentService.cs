using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Common;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Models.DTOs.Responses;

namespace MyBackendApi.Services.Interfaces;

public interface IIncidentService
{
    Task<PagedResultDto<IncidentResponseDto>> GetAllIncidentsAsync(
        bool? unresolvedOnly = null,
        string? subsystem = null,
        int? restrictToUserId = null,
        bool excludeSiteAdminOnlyIncidents = false,
        int page = 1,
        int pageSize = 50,
        IncidentSeverity? severity = null,
        DateTime? createdOn = null,
        CancellationToken ct = default);

    Task<IncidentStatsDto> GetIncidentStatsAsync(
        bool unresolvedOnly = false,
        int? restrictToUserId = null,
        bool excludeSiteAdminOnlyIncidents = false,
        CancellationToken ct = default);

    Task<IReadOnlyList<OfficeIncidentSummaryDto>> GetOfficeSummariesAsync(CancellationToken ct = default);

    Task<PagedResultDto<IncidentResponseDto>> GetOfficeIncidentsAsync(
        string tenantId, int page = 1, int pageSize = 50, CancellationToken ct = default);

    Task<int> GetNewIncidentsCountAsync(
        DateTime since,
        int? restrictToUserId = null,
        bool excludeSiteAdminOnlyIncidents = false,
        CancellationToken ct = default);

    Task<int> GetOfficesOpenIncidentsCountAsync(CancellationToken ct = default);

    Task<IReadOnlyList<CrossOfficeFaultDto>> GetCrossOfficeFaultsAsync(CancellationToken ct = default);

    Task<IncidentResponseDto?> GetIncidentByIdAsync(long id, int? restrictToUserId = null, CancellationToken ct = default);

    // pendingReportId - השורה בתור הקבוע שנמחקת יחד עם שמירת התקרית
    Task<IncidentResponseDto> IngestIncidentAsync(CreateIncidentDto dto, CancellationToken ct = default, long? pendingReportId = null);

    Task MarkAsResolvedAsync(long id, int? restrictToUserId = null, string? resolutionNotes = null, CancellationToken ct = default);

    Task SaveAgentReportAsync(long incidentId, string report, CancellationToken ct = default);
}