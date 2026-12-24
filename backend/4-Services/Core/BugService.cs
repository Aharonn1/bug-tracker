using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Common;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Models.DTOs.Responses;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Interfaces;

namespace MyBackendApi.Services.Core;

public class BugService(AppDbContext context, ICurrentUserProvider currentUserProvider) : IBugService
{
    private const int MaxPageSize = 200;

    public async Task<PagedResultDto<BugReportResponseDto>> GetAllBugsAsync(
        IncidentStatus? statusFilter = null,
        int? restrictToUserId = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query =
            from b in context.BugReports.AsNoTracking()
            join u in context.Users.AsNoTracking() on b.ReportedByUserId equals u.Id into userJoin
            from reporter in userJoin.DefaultIfEmpty()
            select new { Bug = b, ReporterName = reporter.FullName };

        if (statusFilter.HasValue)
        {
            query = query.Where(x => x.Bug.Status == statusFilter.Value);
        }

        // כל משתמש רואה רק את הבאגים שהוא עצמו דיווח - restrictToUserId מגיע null
        // רק כשהמזמין הוא Admin (נקבע ב-Controller)
        if (restrictToUserId.HasValue)
        {
            query = query.Where(x => x.Bug.ReportedByUserId == restrictToUserId.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(x => x.Bug.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(x => MapToResponseDto(x.Bug, x.ReporterName)).ToList();

        return new PagedResultDto<BugReportResponseDto>(items, totalCount, page, pageSize);
    }

    public async Task<BugReportResponseDto> GetBugByIdAsync(int id, int? restrictToUserId = null, CancellationToken cancellationToken = default)
    {
        var bug = await context.BugReports
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

        if (bug is null || (restrictToUserId.HasValue && bug.ReportedByUserId != restrictToUserId.Value))
        {
            throw new BugNotFoundException(id);
        }

        var reporterName = bug.ReportedByUserId.HasValue
            ? await context.Users.AsNoTracking()
                .Where(u => u.Id == bug.ReportedByUserId.Value)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        return MapToResponseDto(bug, reporterName);
    }

    public async Task<BugReportResponseDto> CreateBugAsync(CreateBugReportDto dto, CancellationToken cancellationToken = default)
    {
        if (await FindByClientRequestIdAsync(dto.ClientRequestId, cancellationToken) is { } existing)
        {
            return await MapWithReporterAsync(existing, cancellationToken);
        }

        var bug = new BugReport
        {
            // ה-TenantId נלקח מהמשתמש המזוהה בבקשה (Global Query Filter), לא מגוף
            // הבקשה עצמו - אחרת לקוח יכול "לכתוב" רשומה תחת TenantId של מישהו אחר
            TenantId = context.CurrentTenantId,
            Title = dto.Title,
            Description = dto.Description,
            SystemModule = dto.SystemModule,
            Priority = dto.Priority,
            Status = IncidentStatus.New,
            ReportedByUserId = currentUserProvider.UserId,
            ClientRequestId = dto.ClientRequestId
        };

        context.BugReports.Add(bug);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (dto.ClientRequestId.HasValue)
        {
            // שתי שליחות של אותו דיווח רצו במקביל, והאינדקס הייחודי עצר את השנייה
            context.Entry(bug).State = EntityState.Detached;
            var saved = await FindByClientRequestIdAsync(dto.ClientRequestId, cancellationToken);
            if (saved is null) throw;
            bug = saved;
        }

        return await MapWithReporterAsync(bug, cancellationToken);
    }

    private async Task<BugReport?> FindByClientRequestIdAsync(Guid? clientRequestId, CancellationToken ct) =>
        clientRequestId is null
            ? null
            : await context.BugReports.AsNoTracking().FirstOrDefaultAsync(
                b => b.ReportedByUserId == currentUserProvider.UserId && b.ClientRequestId == clientRequestId, ct);

    private async Task<BugReportResponseDto> MapWithReporterAsync(BugReport bug, CancellationToken ct)
    {
        var reporterName = bug.ReportedByUserId.HasValue
            ? await context.Users.AsNoTracking()
                .Where(u => u.Id == bug.ReportedByUserId.Value)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync(ct)
            : null;

        return MapToResponseDto(bug, reporterName);
    }

    public async Task<BugReportResponseDto> UpdateBugStatusAsync(int id, IncidentStatus status, int? restrictToUserId = null, CancellationToken cancellationToken = default)
    {
        var bug = await context.BugReports.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

        // אותה הגנה כמו ב-GetBugByIdAsync: משתמש רגיל (restrictToUserId != null)
        // לא יכול לשנות סטטוס של באג שלא הוא דיווח - גם אם הוא באותו טננט.
        // "לא נמצא" ולא "אין הרשאה", כדי לא לחשוף בכלל שהרשומה קיימת
        if (bug is null || (restrictToUserId.HasValue && bug.ReportedByUserId != restrictToUserId.Value))
        {
            throw new BugNotFoundException(id);
        }

        bug.Status = status;
        bug.ResolvedAt = status == IncidentStatus.Closed ? DateTime.UtcNow : null;

        await context.SaveChangesAsync(cancellationToken);

        var reporterName = bug.ReportedByUserId.HasValue
            ? await context.Users.AsNoTracking()
                .Where(u => u.Id == bug.ReportedByUserId.Value)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        return MapToResponseDto(bug, reporterName);
    }

    public async Task<bool> DeleteBugAsync(int id, int? restrictToUserId = null, CancellationToken cancellationToken = default)
    {
        // שאילתת Where מפורשת (ולא FindAsync) כדי להבטיח שה-Global Query Filter
        // של ה-Tenant מוחל - כך באג של לקוח אחר לא ניתן למחיקה.
        // אותה הגנה גם ברמת המשתמש: רגיל לא יכול למחוק באג שלא הוא דיווח
        var bug = await context.BugReports.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (bug is null || (restrictToUserId.HasValue && bug.ReportedByUserId != restrictToUserId.Value))
        {
            return false;
        }

        context.BugReports.Remove(bug);
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static BugReportResponseDto MapToResponseDto(BugReport bug, string? reporterName = null) =>
        new(
            bug.Id,
            bug.TenantId,
            bug.Title,
            bug.Description,
            bug.SystemModule,
            bug.Priority,
            bug.Status,
            bug.CreatedAt,
            bug.ResolvedAt,
            bug.ReportedByUserId,
            reporterName
        );
}