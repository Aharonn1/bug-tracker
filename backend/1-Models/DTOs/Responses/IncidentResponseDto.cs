using MyBackendApi.Models.Common;

namespace MyBackendApi.Models.DTOs.Responses;

public record IncidentResponseDto(
    long IncidentId,
    string TenantId,
    string ErrorCode,
    string Category,
    string Subsystem,
    IncidentSeverity Severity,
    IncidentStatus Status,
    string HebrewDescription,
    string? CaseNumber,
    string? ExternalReferenceId,
    string? ClientStationId,
    string? UserId,
    string ErrorMessage,
    string? ResolutionPlaybook,
    string? RecommendedAction,
    string? RootCauseSummary,
    bool IsResolved,
    int OccurrencesCount,
    DateTime CreatedAt,
    DateTime LastSeenAt,
    DateTime LastOpenedAt,
    DateTime? ResolvedAt,
    string? ResolutionNotes,
    string? RawPayload,
    string? StackTrace,
    string? CodeLocationFilePath,
    int? CodeLocationLine,
    // "main" כברירת מחדל, או commit sha אם נמצא דיפלוי מתועד של הקומפוננטה
    // הרלוונטית (backend/frontend, נגזר מהקידומת של CodeLocationFilePath)
    // שהיה חי בזמן שהתקרית נוצרה - ראו IncidentService.ResolveCodeLocationRef.
    // זה מקור האמת היחיד לבניית קישור GitHub - גם ה-UI וגם ה-RCA agent
    // משתמשים בזה, במקום לבנות "main" בעצמם בנפרד
    string CodeLocationRef,
    // דוח ה-AI *האחרון* שנוצר עבור התקרית הזו - גם מהרצה אוטומטית ברקע
    // (AZURE_PLATFORM_ISSUE חדשה) וגם מלחיצה ידנית על "חקור". null רק אם
    // מעולם לא נחקרה. קיומו הוא מה שגורם ל"חקור" להציג תשובה מיד בלי
    // לשלם שוב ל-AI - ראו useAgentDiagnosis.ts בפרונט
    string? AutoRcaReport,
    DateTime? AutoRcaReportGeneratedAt,
    DateTime? LastSpikeAt,
    string? LastTraceId,
    IReadOnlyList<IncidentReporterDto> ReportedByUsers
);

// כל משתמש שנתקל בתקרית הזו לפחות פעם אחת, כמה פעמים, ומתי לאחרונה.
// Role כלול כדי שהצד-לקוח יוכל להחריג SiteAdmin מתצוגות "פעילות העובדים
// במשרד שלי" - הפעילות שלו היא לרוב בדיקות/ניהול, לא "עובד שנתקל בתקלה"
public record IncidentReporterDto(
    int UserId,
    string UserName,
    UserRole Role,
    int OccurrenceCount,
    DateTime LastSeenAt
);