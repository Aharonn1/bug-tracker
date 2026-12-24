using System.ComponentModel.DataAnnotations;
using MyBackendApi.Models.Common;

namespace MyBackendApi.Models.DTOs.Ingestion;

public record CreateBugReportDto(
    [Required] string Title,
    [Required] string Description,
    string SystemModule,
    IncidentSeverity Priority,
    // מזהה שהדפדפן נותן לדיווח ושולח שוב בניסיון חוזר. null מלקוח ישן
    Guid? ClientRequestId = null
);

public record UpdateBugStatusDto(
    IncidentStatus Status
);