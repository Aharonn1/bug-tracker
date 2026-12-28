using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.Common;
using MyBackendApi.Models.DTOs.Common;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Models.DTOs.Responses;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Agent;
using MyBackendApi.Services.Deduplication;
using MyBackendApi.Services.Interfaces;
using MyBackendApi.Services.Realtime;

namespace MyBackendApi.Services.Core;

public class IncidentService(
    AppDbContext context,
    ErrorDeduplicationService deduplicationService,
    IIncidentNotificationService notificationService,
    ErrorCatalogCacheService catalogCache,
    DeploymentHistoryService deploymentHistory,
    IncidentPushNotifier pushNotifier,
    IServiceScopeFactory scopeFactory,
    ILogger<IncidentService> logger) : IIncidentService
{
    private const int MaxPageSize = 200;
    private const int TrendDays = 14;
    private const string MainOfficeTenantId = "default-tenant";
    // המשרדים המדומים של "בדיקת עומס משרדים" (SCALE_TEST_TENANT_PREFIX בפרונט)
    private const string ScaleTestTenantPrefix = "scale-test-tenant-";

    // נעילה בתוך-תהליך לכל (tenant, fingerprint) - זה מה שבאמת פותר את מירוץ
    // ה-dedup תחת עיבוד מקביל (ראו IncidentIngestionWorker): כמה worker-ים
    // יכולים לעבד בו-זמנית תקריות *שונות* לגמרי, אבל רק אחד בכל רגע נתון
    // יכול לעבד את *אותה* תקרית בדיוק. נבדק אמפירית מול retry-with-backoff
    // בלבד על ה-DB (RowVersion/DbUpdateConcurrencyException) - תחת עומס אמיתי
    // (25 בקשות זהות במקביל) זה עדיין איבד דיווחים ויצר כפילות; הנעילה הזו
    // מבטלת את המירוץ מהיסוד במקום לנסות "לנצח" אותו שוב ושוב.
    // ה-Dictionary גדל עם כל fingerprint חדש וממש לא מתנקה - מקובל כי מספר
    // סוגי השגיאות השונים בפועל קטן ויציב, לא יחסי לכמות הבקשות
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> IncidentLocks = new();

    private static SemaphoreSlim GetIncidentLock(string tenantId, string fingerprint) =>
        IncidentLocks.GetOrAdd($"{tenantId}:{fingerprint}", static _ => new SemaphoreSlim(1, 1));

    // נקודת-אמת יחידה לכלל הראות - כל מי שצריך לדעת "אילו תקריות המזמין הזה
    // בכלל רשאי לראות" (הרשימה המלאה, וגם ספירת ה"חדשות") עובר דרך כאן, כדי
    // שהכללים לעולם לא יתבדרו בין שתי שאילתות נפרדות
    private IQueryable<SystemErrorIncident> BuildVisibleIncidentsQuery(int? restrictToUserId, bool excludeSiteAdminOnlyIncidents)
    {
        var query = context.SystemErrorIncidents.AsNoTracking().AsQueryable();

        // ה-Global Query Filter כבר מסנן לפי המשרד, אבל הוא מתורגם ל-"המשרד שלי
        // OR אני SiteAdmin", ובגלל ה-OR המסד סורק את התקלות של כל המשרדים בכל
        // בקשה. התנאי הנוסף לא משנה מה רואים, רק מאפשר להשתמש באינדקס של המשרד
        if (!context.CurrentUserIsSiteAdmin)
        {
            var tenantId = context.CurrentTenantId;
            query = query.Where(i => i.TenantId == tenantId);
        }

        // כל משתמש רואה רק תקריות שהוא עצמו נתקל בהן; restrictToUserId מגיע
        // null רק כשהמזמין הוא Admin (נקבע ב-Controller)
        if (restrictToUserId.HasValue)
        {
            query = query.Where(i => i.Reporters.Any(r => r.UserId == restrictToUserId.Value));
        }

        // מנהל/ת משרד (Admin, לא SiteAdmin) לא אמורה לראות תקריות שאין להן
        // מדווח-עובד מזוהה כלל - לא תקריות "לא מזוהות" ולא תקריות שדווחו רק
        // ע"י ה-SiteAdmin חוצה-הלקוחות (פעילות בדיקות/ניהול, לא עובד שלה).
        // ל-SiteAdmin עצמו (excludeSiteAdminOnlyIncidents=false) יש ראות מלאה
        if (excludeSiteAdminOnlyIncidents)
        {
            query = query.Where(i => i.Reporters.Any(r => r.User.Role != UserRole.SiteAdmin));
        }

        return query;
    }

    public async Task<PagedResultDto<IncidentResponseDto>> GetAllIncidentsAsync(
        bool? unresolvedOnly = null,
        string? subsystem = null,
        int? restrictToUserId = null,
        bool excludeSiteAdminOnlyIncidents = false,
        int page = 1,
        int pageSize = 50,
        IncidentSeverity? severity = null,
        DateTime? createdOn = null,
        CancellationToken ct = default)
    {
        var query = BuildVisibleIncidentsQuery(restrictToUserId, excludeSiteAdminOnlyIncidents);

        if (unresolvedOnly == true)
        {
            query = query.Where(i => !i.IsResolved);
        }

        // הוחלף מסינון בזיכרון (אחרי טעינת כל השורות) ל-subquery שמתורגם ל-SQL -
        // כי בלי זה, pagination לפי subsystem היה לא עקבי: היינו דפדפים לפי
        // העמוד *לפני* הסינון, ומקבלים עמודים עם פחות (או אפס) תוצאות אחריו
        if (!string.IsNullOrWhiteSpace(subsystem))
        {
            // מהמטמון, לא שאילתה נפרדת - עדיין מתורגם ל-SQL IN (...) תקין
            // (EF מתרגם Contains על אוסף-בזיכרון לפרמטר), אז עדיין לא חוזרים
            // לבאג ה-pagination שהוזכר למעלה (הסינון עדיין קורה ב-SQL, לא בזיכרון)
            var allCatalogs = await catalogCache.GetAllAsync(ct);
            var errorCodesForSubsystem = allCatalogs.Values
                .Where(c => c.Subsystem == subsystem)
                .Select(c => c.ErrorCode)
                .ToList();
            query = query.Where(i => errorCodesForSubsystem.Contains(i.ErrorCode));
        }

        if (severity.HasValue)
        {
            var catalogs = await catalogCache.GetAllAsync(ct);
            // קוד שלא בקטלוג מוצג כ-Medium (ראו SeverityOf), אז Medium הוא "כל השאר"
            var isMedium = severity == IncidentSeverity.Medium;
            var codes = catalogs.Values
                .Where(c => isMedium ? c.SeverityLevel != IncidentSeverity.Medium : c.SeverityLevel == severity)
                .Select(c => c.ErrorCode)
                .ToList();
            query = query.Where(i => codes.Contains(i.ErrorCode) != isMedium);
        }

        if (createdOn.HasValue)
        {
            var from = createdOn.Value.Date;
            var to = from.AddDays(1);
            query = query.Where(i => i.CreatedAt >= from && i.CreatedAt < to);
        }

        return await ToPageAsync(query, query.OrderByDescending(i => i.LastOpenedAt), page, pageSize, ct);
    }

    private async Task<PagedResultDto<IncidentResponseDto>> ToPageAsync(
        IQueryable<SystemErrorIncident> query, IOrderedQueryable<SystemErrorIncident> ordered, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var incidents = await ordered
            .Include(i => i.Details)
            .Include(i => i.Reporters).ThenInclude(r => r.User)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        // כשהכול נכנס בעמוד הראשון, המספר כבר ידוע ואין צורך בשאילתת ספירה
        var totalCount = page == 1 && incidents.Count < pageSize ? incidents.Count : await query.CountAsync(ct);

        // Join "רך" מול הקטלוג (לא FK אמיתי) - כי תקרית עם קוד שגיאה שעוד לא
        // תועד בקטלוג עדיין חייבת להישמר ולהיות גלויה כאן. מהמטמון (לא
        // שאילתה חדשה בכל קריאה) - ראו ErrorCatalogCacheService
        var catalogs = await catalogCache.GetAllAsync(ct);
        var deployments = await deploymentHistory.GetAllAsync(ct);

        var items = incidents.Select(i => MapToResponseDto(i, catalogs.GetValueOrDefault(i.ErrorCode), deployments)).ToList();

        return new PagedResultDto<IncidentResponseDto>(items, totalCount, page, pageSize);
    }

    // משתמש באותו BuildVisibleIncidentsQuery כמו הרשימה המלאה - כך ש"מה חדש"
    // לעולם לא יכלול יותר ממה ש"מה רואים בכלל" כבר מאפשר לאותו משתמש
    public async Task<int> GetNewIncidentsCountAsync(
        DateTime since,
        int? restrictToUserId = null,
        bool excludeSiteAdminOnlyIncidents = false,
        CancellationToken ct = default)
    {
        var query = BuildVisibleIncidentsQuery(restrictToUserId, excludeSiteAdminOnlyIncidents);
        return await query.CountAsync(i => i.LastOpenedAt > since, ct);
    }

    private static IncidentSeverity SeverityOf(string errorCode, IReadOnlyDictionary<string, ErrorCatalog> catalogs) =>
        catalogs.GetValueOrDefault(errorCode)?.SeverityLevel ?? IncidentSeverity.Medium;

    // המספרים והגרפים במסך התקלות. נספרים כאן ולא בדפדפן, כי הדפדפן מחזיק רק
    // עמוד אחד. unresolvedOnly משפיע על הפילוחים, כמו על הרשימה שמתחתיהם
    public async Task<IncidentStatsDto> GetIncidentStatsAsync(
        bool unresolvedOnly = false,
        int? restrictToUserId = null,
        bool excludeSiteAdminOnlyIncidents = false,
        CancellationToken ct = default)
    {
        var visible = BuildVisibleIncidentsQuery(restrictToUserId, excludeSiteAdminOnlyIncidents);
        var catalogs = await catalogCache.GetAllAsync(ct);

        var groups = await visible
            .GroupBy(i => new { i.ErrorCode, i.IsResolved })
            .Select(g => new { g.Key.ErrorCode, g.Key.IsResolved, Count = g.Count() })
            .ToListAsync(ct);

        var trendStart = DateTime.UtcNow.Date.AddDays(1 - TrendDays);
        var daily = await visible
            .Where(i => i.CreatedAt >= trendStart && (!unresolvedOnly || !i.IsResolved))
            .GroupBy(i => i.CreatedAt.Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var countByDay = daily.ToDictionary(d => d.Day, d => d.Count);

        var open = groups.Where(g => !g.IsResolved).ToList();
        return new IncidentStatsDto(
            open.Sum(g => g.Count),
            open.Where(g => SeverityOf(g.ErrorCode, catalogs) == IncidentSeverity.Critical).Sum(g => g.Count),
            (unresolvedOnly ? open : groups)
                .GroupBy(g => (int)SeverityOf(g.ErrorCode, catalogs))
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Count)),
            Enumerable.Range(0, TrendDays)
                .Select(offset => trendStart.AddDays(offset))
                .Select(day => new DailyIncidentCountDto(DateOnly.FromDateTime(day), countByDay.GetValueOrDefault(day)))
                .ToList());
    }

    // התקלות שמופיעות ב"סקירת משרדים". תקלה בלי מדווח מזוהה (למשל לפני
    // התחברות) נספרת למשרד שלה; תקלה שרק ה-SiteAdmin דיווח עליה היא בדיקה ולא
    // פעילות של המשרד. המשרד הראשי הפוך: ה-SiteAdmin הוא העובד שלו, ומה שבלי
    // מדווח הוא התראות תשתית של Azure ולא תקלה של משרד
    private IQueryable<SystemErrorIncident> BuildOfficeIncidentsQuery() =>
        context.SystemErrorIncidents.AsNoTracking()
            .Where(i => !i.TenantId.StartsWith(ScaleTestTenantPrefix))
            .Where(i => i.TenantId == MainOfficeTenantId
                ? i.Reporters.Any()
                : !i.Reporters.Any() || i.Reporters.Any(r => r.User.Role != UserRole.SiteAdmin));

    public async Task<IReadOnlyList<OfficeIncidentSummaryDto>> GetOfficeSummariesAsync(CancellationToken ct = default)
    {
        var catalogs = await catalogCache.GetAllAsync(ct);
        var groups = await BuildOfficeIncidentsQuery()
            .GroupBy(i => new { i.TenantId, i.ErrorCode, i.IsResolved })
            .Select(g => new { g.Key.TenantId, g.Key.ErrorCode, g.Key.IsResolved, Count = g.Count() })
            .ToListAsync(ct);

        return groups
            .GroupBy(g => g.TenantId)
            .Select(office => new OfficeIncidentSummaryDto(
                office.Key,
                office.Sum(g => g.Count),
                office.Where(g => !g.IsResolved).Sum(g => g.Count),
                office.GroupBy(g => (int)SeverityOf(g.ErrorCode, catalogs))
                    .ToDictionary(g => g.Key, g => g.Sum(x => x.Count))))
            .ToList();
    }

    // הפתוחות קודם, כדי שתקלה פתוחה ישנה לא תיקבר מאחורי תקלות שכבר נפתרו
    public Task<PagedResultDto<IncidentResponseDto>> GetOfficeIncidentsAsync(
        string tenantId, int page = 1, int pageSize = 50, CancellationToken ct = default)
    {
        var query = BuildOfficeIncidentsQuery().Where(i => i.TenantId == tenantId);
        return ToPageAsync(query, query.OrderBy(i => i.IsResolved).ThenByDescending(i => i.LastOpenedAt), page, pageSize, ct);
    }

    // תג המספר ליד "סקירת משרדים" בניווט - בדיוק התקלות הפתוחות שהעמוד עצמו מציג
    public async Task<int> GetOfficesOpenIncidentsCountAsync(CancellationToken ct = default)
    {
        return await BuildOfficeIncidentsQuery().CountAsync(i => !i.IsResolved, ct);
    }

    // תקלה שפעילה בכמה משרדים באותה יממה. בלי חלון הזמן, שני ניתוקי אינטרנט
    // מחודשים שונים היו נראים כמו אירוע אחד
    private static readonly TimeSpan CrossOfficeWindow = TimeSpan.FromHours(24);
    private const int MaxCrossOfficeFaults = 20;

    private IQueryable<SystemErrorIncident> BuildActiveOfficeIncidentsQuery()
    {
        var since = DateTime.UtcNow - CrossOfficeWindow;
        return BuildOfficeIncidentsQuery().Where(i => !i.IsResolved && i.LastSeenAt >= since);
    }

    public async Task<IReadOnlyList<CrossOfficeFaultDto>> GetCrossOfficeFaultsAsync(CancellationToken ct = default)
    {
        // החתימה זהה בכל המשרדים, ובכל משרד יש לה שורה אחת לכל היותר
        var fingerprints = await BuildActiveOfficeIncidentsQuery()
            .GroupBy(i => i.ErrorFingerprintHash)
            .Where(g => g.Count() > 1)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .Take(MaxCrossOfficeFaults)
            .ToListAsync(ct);
        if (fingerprints.Count == 0) return [];

        var rows = await BuildActiveOfficeIncidentsQuery()
            .Where(i => fingerprints.Contains(i.ErrorFingerprintHash))
            .Select(i => new { i.ErrorFingerprintHash, i.IncidentId, i.TenantId, i.ErrorCode, i.ErrorMessage, i.OccurrencesCount, i.CreatedAt, i.LastSeenAt })
            .ToListAsync(ct);
        var catalogs = await catalogCache.GetAllAsync(ct);

        return rows
            .GroupBy(r => r.ErrorFingerprintHash)
            .Select(g =>
            {
                var latest = g.MaxBy(r => r.LastSeenAt)!;
                return new CrossOfficeFaultDto(
                    latest.ErrorCode,
                    catalogs.GetValueOrDefault(latest.ErrorCode)?.HebrewDescription ?? latest.ErrorMessage,
                    latest.ErrorMessage,
                    (int)SeverityOf(latest.ErrorCode, catalogs),
                    latest.IncidentId,
                    g.Sum(r => r.OccurrencesCount),
                    g.Min(r => r.CreatedAt),
                    latest.LastSeenAt,
                    g.OrderByDescending(r => r.OccurrencesCount).Select(r => r.TenantId).ToList());
            })
            .OrderByDescending(f => f.TenantIds.Count)
            .ThenByDescending(f => f.LastSeenAt)
            .ToList();
    }

    public async Task<IncidentResponseDto?> GetIncidentByIdAsync(long id, int? restrictToUserId = null, CancellationToken ct = default)
    {
        var incident = await context.SystemErrorIncidents
            .AsNoTracking()
            .Include(i => i.Details)
            .Include(i => i.Reporters).ThenInclude(r => r.User)
            .FirstOrDefaultAsync(i => i.IncidentId == id, ct);

        if (incident is null || (restrictToUserId.HasValue && incident.Reporters.All(r => r.UserId != restrictToUserId.Value)))
        {
            throw new IncidentNotFoundException(id);
        }

        var catalog = await catalogCache.GetByCodeAsync(incident.ErrorCode, ct);
        var deployments = await deploymentHistory.GetAllAsync(ct);

        return MapToResponseDto(incident, catalog, deployments);
    }

    public async Task<IncidentResponseDto> IngestIncidentAsync(CreateIncidentDto dto, CancellationToken ct = default, long? pendingReportId = null)
    {
        // חתימת ה-Fingerprint מחושבת בשרת (לא נלקחת מהלקוח) - כך שני לקוחות שונים
        // שמדווחים אותה שגיאה בדיוק מקבלים תמיד את אותה חתימה
        var fingerprint = deduplicationService.GenerateFingerprint(dto.ErrorCode, dto.ErrorMessage, dto.StackTrace);

        // נועל רק לפי (tenant, fingerprint) - דיווחים על תקריות *שונות* ממשיכים
        // להתעבד במקביל לגמרי בלי להמתין זה לזה. רק דיווחים על *אותה* תקרית
        // מתואמים כאן, שזה בדיוק המקרה שדורש את זה
        var incidentLock = GetIncidentLock(dto.TenantId, fingerprint);
        await incidentLock.WaitAsync(ct);
        try
        {
            return await IngestLockedAsync(dto, fingerprint, pendingReportId, ct);
        }
        finally
        {
            incidentLock.Release();
        }
    }

    private async Task<IncidentResponseDto> IngestLockedAsync(CreateIncidentDto dto, string fingerprint, long? pendingReportId, CancellationToken ct)
    {
        // בדיקת כפילות לפי האינדקס המורכב (TenantId, ErrorFingerprintHash) - אם
        // התקרית כבר קיימת ללקוח הזה, סופרים הישנות נוספת במקום ליצור שורה כפולה.
        // IgnoreQueryFilters כי אנחנו בתוך ה-Background Worker (בלי HttpContext) -
        // הסינון הרגיל היה מנסה להעריך CurrentTenantId ונופל; מסננים ידנית לפי
        // dto.TenantId שכבר הוחלף בערך המהימן ב-Controller
        var exists = await context.SystemErrorIncidents
            .IgnoreQueryFilters()
            .AnyAsync(i => i.TenantId == dto.TenantId && i.ErrorFingerprintHash == fingerprint, ct);

        long incidentId;

        if (exists)
        {
            incidentId = await ApplyToExistingIncidentAsync(dto.TenantId, fingerprint, dto, pendingReportId, ct);
        }
        else
        {
            try
            {
                incidentId = await CreateNewIncidentAsync(dto, fingerprint, pendingReportId, ct);
            }
            catch (DbUpdateException)
            {
                // מירוץ בהכנסה שעדיין אפשרי חרף הנעילה בתוך-תהליך: למשל אם
                // יום אחד יהיו כמה instances של ה-App Service (הנעילה כאן היא
                // per-process, לא משותפת ביניהם). האינדקס הייחודי ב-DB
                // (TenantId, ErrorFingerprintHash) הוא קו ההגנה השני, גלובלי
                context.ChangeTracker.Clear();
                incidentId = await ApplyToExistingIncidentAsync(dto.TenantId, fingerprint, dto, pendingReportId, ct);
            }
        }

        // טוענים מחדש עם ה-Include-ים הדרושים לתשובה, כדי לא להסתמך על fix-up
        // של navigation properties אחרי SaveChanges על ישויות שלא נטענו מראש.
        // IgnoreQueryFilters מאותה סיבה כמו למעלה - עדיין בתוך ה-Background Worker
        var saved = await context.SystemErrorIncidents
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(i => i.Details)
            .Include(i => i.Reporters).ThenInclude(r => r.User)
            .FirstAsync(i => i.IncidentId == incidentId, ct);

        var catalog = await catalogCache.GetByCodeAsync(saved.ErrorCode, ct);
        var deployments = await deploymentHistory.GetAllAsync(ct);

        return MapToResponseDto(saved, catalog, deployments);
    }

    // המחיקה מהתור נכנסת לאותו SaveChanges של התקרית, כלומר לאותה טרנזקציה:
    // נפילה באמצע משאירה את שניהם או אף אחד. אם שרת אחר כבר עיבד את הדיווח,
    // המחיקה נכשלת (DbUpdateConcurrencyException) והספירה הכפולה לא נשמרת
    private void RemoveFromQueueOnSave(long? pendingReportId)
    {
        if (pendingReportId is { } id)
        {
            context.PendingIncidentReports.Remove(new PendingIncidentReport { Id = id });
        }
    }

    private const int MaxConcurrencyRetries = 5;

    // מקבל קריטריון חיפוש (לא ישות כבר-טעונה!) כי הוא טוען מחדש מהתחלה בכל
    // ניסיון. זה מה שמגן בפועל מול worker-ים מקבילים שעדכנו את *אותה* שורה
    // בדיוק בין הטעינה שלנו לשמירה: SystemErrorIncident.RowVersion (Optimistic
    // Concurrency) גורם אז ל-DbUpdateConcurrencyException - בלי retry שטוען
    // גרסה טרייה, זה היה אובדן עדכון שקט (הדיווח נזרק, לא נכתב בכלל)
    private async Task<long> ApplyToExistingIncidentAsync(string tenantId, string fingerprint, CreateIncidentDto dto, long? pendingReportId, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
        {
            var existing = await context.SystemErrorIncidents
                .IgnoreQueryFilters()
                .Include(i => i.Reporters)
                .FirstAsync(i => i.TenantId == tenantId && i.ErrorFingerprintHash == fingerprint, ct);

            existing.OccurrencesCount++;
            existing.LastSeenAt = DateTime.UtcNow;
            existing.LastTraceId = ValidTraceId(dto.TraceId) ?? existing.LastTraceId;
            RemoveFromQueueOnSave(pendingReportId);

            // תקלה שסומנה כפתורה וחזרה נפתחת מחדש. ResolutionNotes נשאר, כדי
            // שיראו מה נוסה בפעם הקודמת. דיווח שהתקבל לפני הסגירה ורק עובד
            // אחריה הוא לא חזרה של התקלה
            var reopened = existing.IsResolved && (dto.ReceivedAt is null || dto.ReceivedAt > existing.ResolvedAt);
            if (reopened)
            {
                existing.IsResolved = false;
                existing.Status = IncidentStatus.New;
                existing.ResolvedAt = null;
                existing.LastOpenedAt = DateTime.UtcNow;
            }

            var spike = await CountInHourAsync(existing, dto.ReceivedAt ?? DateTime.UtcNow, ct);
            // על תקלה שנפתחה מחדש כבר יוצאת התראה, ותקלה סגורה לא מעניינת
            if (reopened || existing.IsResolved) spike = null;
            if (spike is not null) existing.LastSpikeAt = DateTime.UtcNow;

            // מוסיפים/מעדכנים את המשתמש הזה ברשימת המדווחים - כל משתמש חדש
            // שנתקל בתקרית נשמר, ולא רק "האחרון" (רבים-לרבים, לא דריסה)
            if (dto.ReportedByUserId.HasValue)
            {
                var reporter = existing.Reporters.FirstOrDefault(r => r.UserId == dto.ReportedByUserId.Value);
                if (reporter is not null)
                {
                    reporter.OccurrenceCount++;
                    reporter.LastSeenAt = DateTime.UtcNow;
                }
                else
                {
                    existing.Reporters.Add(new IncidentReporter { UserId = dto.ReportedByUserId.Value });
                }
            }

            try
            {
                await context.SaveChangesAsync(ct);
                // בלי סוכן ה-AI בכוונה: הוא רץ אוטומטית רק על תקלה חדשה לגמרי
                if (reopened) await AlertAsync(existing, () => notificationService.NotifyIncidentOpenedAsync(existing, reopened: true, ct));
                if (spike is not null) await AlertAsync(existing, () => notificationService.NotifyIncidentSpikeAsync(existing, spike, ct));
                return existing.IncidentId;
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxConcurrencyRetries)
            {
                // worker מקביל אחר כבר שינה את ה-RowVersion בין הטעינה שלנו
                // לשמירה - מנקים את המעקב ומנסים שוב עם גרסה טרייה מה-DB
                context.ChangeTracker.Clear();
            }
        }

        // לא אמור לקרות בפועל (5 ניסיונות מול התנגשות אמיתית זה הרבה), אבל
        // עדיף חריגה ברורה על אובדן שקט אם זה בכל זאת קורה
        throw new InvalidOperationException(
            $"כשל בעדכון תקרית קיימת (Tenant={tenantId}, Fingerprint={fingerprint}) אחרי {MaxConcurrencyRetries} ניסיונות עקב התנגשויות מקבילות חוזרות");
    }

    // סופר את הדיווח בשעה שבה התקבל, ומחזיר זינוק אם צריך להתריע עליו.
    // לא שומר: השינוי נכנס לאותו SaveChanges של התקרית
    private async Task<IncidentSpike?> CountInHourAsync(SystemErrorIncident incident, DateTime receivedAt, CancellationToken ct)
    {
        var hour = IncidentSpike.HourOf(receivedAt);
        var baselineStart = hour - IncidentSpike.BaselineWindow;

        var current = await context.IncidentHourlyCounts.FindAsync([incident.IncidentId, hour], ct);
        if (current is null)
        {
            current = new IncidentHourlyCount { IncidentId = incident.IncidentId, HourStart = hour };
            context.IncidentHourlyCounts.Add(current);
            // פעם בשעה לכל תקלה, כדי שהטבלה לא תגדל בלי סוף
            context.IncidentHourlyCounts.RemoveRange(await context.IncidentHourlyCounts
                .Where(c => c.IncidentId == incident.IncidentId && c.HourStart < baselineStart)
                .ToListAsync(ct));
        }
        current.Count++;

        if (current.Count < IncidentSpike.MinOccurrences
            || incident.LastSpikeAt > DateTime.UtcNow - IncidentSpike.QuietPeriod)
        {
            return null;
        }

        var previousDay = await context.IncidentHourlyCounts
            .Where(c => c.IncidentId == incident.IncidentId && c.HourStart >= baselineStart && c.HourStart < hour)
            .SumAsync(c => c.Count, ct);
        return IncidentSpike.Detect(current.Count, previousDay);
    }

    // הדיווח פתוח גם בלי התחברות, אז לא שומרים כמזהה מעקב סתם טקסט
    private static string? ValidTraceId(string? traceId) =>
        OpsInsightsService.IsTraceId(traceId) ? traceId : null;

    private async Task<long> CreateNewIncidentAsync(CreateIncidentDto dto, string fingerprint, long? pendingReportId, CancellationToken ct)
    {
        var incident = new SystemErrorIncident
        {
            // הערה: dto.TenantId כבר "הוחלף" ב-Controller בזמן שהיה HttpContext
            // זמין (לפני שנכנס לתור) בערך המהימן מה-header - כאן, בתוך ה-Background
            // Worker, אין HttpContext, ולכן לא ניתן להשתמש ב-context.CurrentTenantId
            TenantId = dto.TenantId,
            ErrorCode = dto.ErrorCode,
            ErrorMessage = dto.ErrorMessage,
            CaseNumber = dto.CaseNumber,
            ExternalReferenceId = dto.ExternalReferenceId,
            ClientStationId = dto.ClientStationId,
            UserId = dto.UserId,
            ErrorFingerprintHash = fingerprint,
            Status = IncidentStatus.New,
            LastTraceId = ValidTraceId(dto.TraceId),
            Details = new IncidentDetailPayload
            {
                StackTrace = dto.StackTrace,
                RawPayload = dto.RawPayload,
                ClientCodeLocationFilePath = dto.CodeLocationFilePath,
                ClientCodeLocationLine = dto.CodeLocationLine
            }
        };

        if (dto.ReportedByUserId.HasValue)
        {
            incident.Reporters.Add(new IncidentReporter { UserId = dto.ReportedByUserId.Value });
        }

        context.SystemErrorIncidents.Add(incident);
        context.IncidentHourlyCounts.Add(new IncidentHourlyCount
        {
            Incident = incident,
            HourStart = IncidentSpike.HourOf(dto.ReceivedAt ?? DateTime.UtcNow),
            Count = 1,
        });
        RemoveFromQueueOnSave(pendingReportId);
        await context.SaveChangesAsync(ct);

        await AlertAsync(incident, () => notificationService.NotifyIncidentOpenedAsync(incident, reopened: false, ct));

        // רק על fingerprint חדש לגמרי, לא על הישנות - כך
        // שסוכן ה-AI לא רץ שוב על כל occurrence נוסף של אותה תקרית בדיוק.
        // לא מוקטר (await) בכוונה - רץ ברקע, לא תופס slot של ה-ingestion
        // worker לכל משך קריאת ה-AI (שניות עד עשרות שניות)
        if (incident.ErrorCode == "AZURE_PLATFORM_ISSUE")
        {
            _ = RunAutoRcaInBackgroundAsync(incident.IncidentId);
        }

        return incident.IncidentId;
    }

    // התראה על תקלה חדשה, על תקלה פתורה שחזרה או על זינוק, ולא על כל הישנות
    // (שם רק המונה עולה). כשל כאן לעולם לא מפיל את הקליטה - התקרית כבר נשמרה
    private async Task AlertAsync(SystemErrorIncident incident, Func<Task> notify)
    {
        try
        {
            await notify();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "כשל בשליחת התראה על תקרית {IncidentId} - התקרית עצמה נשמרה בהצלחה", incident.IncidentId);
        }

        // אם אין אף client מחובר (או שה-WebSocket חסום ברשת ארגונית), הפולינג
        // האיטי יותר עדיין יביא את העדכון
        try
        {
            await pushNotifier.NotifyNewIncidentAsync(incident.TenantId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "כשל בדחיפת עדכון בזמן-אמת עבור תקרית {IncidentId} - הלקוחות עדיין יקבלו עדכון בפולינג", incident.IncidentId);
        }
    }

    // רץ מנותק מהבקשה/מה-scope הנוכחי בכוונה - ה-scope שה-Ingestion Worker פתח
    // עבור הפריט הזה ייסגר ברגע ש-IngestIncidentAsync יחזיר (לפני שהקריאה הזו
    // בכלל מתחילה), אז חובה scope עצמאי חדש לגמרי, בדיוק כמו ב-Dead-Letter
    // writer הקיים (IncidentIngestionWorker). בולע כל
    // כשל בשקט - זו תוספת-עזר, אף פעם לא אמורה להשפיע על קליטת התקרית עצמה
    private async Task RunAutoRcaInBackgroundAsync(long incidentId)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var sp = scope.ServiceProvider;

            var db = sp.GetRequiredService<AppDbContext>();
            var rcaAgent = sp.GetRequiredService<IRcaAgentService>();
            var serviceHealthReader = sp.GetRequiredService<AzureServiceHealthReader>();
            var deploymentHistory = sp.GetRequiredService<DeploymentHistoryService>();
            var catalogCacheScoped = sp.GetRequiredService<ErrorCatalogCacheService>();

            var incident = await db.SystemErrorIncidents
                .IgnoreQueryFilters()
                .Include(i => i.Details)
                .FirstOrDefaultAsync(i => i.IncidentId == incidentId, CancellationToken.None);
            if (incident is null) return;

            var catalog = await catalogCacheScoped.GetByCodeAsync(incident.ErrorCode, CancellationToken.None);

            var azureServiceHealthSummary = await AzureIncidentAiContext.GetActiveServiceHealthSummaryAsync(
                serviceHealthReader, logger, incidentId, CancellationToken.None);
            var deployContextSummary = await AzureIncidentAiContext.GetDeployContextSummaryAsync(
                deploymentHistory, incident.Details?.ClientCodeLocationFilePath, incident.CreatedAt, incidentId, logger, CancellationToken.None);
            // היה "main" קשיח כאן - תמיד קוד *נוכחי*, בלי קשר למה שבאמת היה
            // פרוס כשהתקרית נוצרה. עכשיו אותה לוגיקה בדיוק כמו ברשימת התקריות
            // (MapToResponseDto/ResolveCodeLocationRef), רק בגרסה אסינכרונית
            // לתקרית בודדת אחת - לא טוענת את כל טבלת הדיפלויים סתם
            var codeLocationRef = await AzureIncidentAiContext.ResolveCodeLocationRefAsync(
                deploymentHistory, incident.Details?.ClientCodeLocationFilePath, incident.CreatedAt, CancellationToken.None);

            var report = await rcaAgent.AnalyzeAndRemediateIncidentAsync(
                incidentId,
                incident.ErrorCode,
                incident.ErrorMessage,
                catalog?.Category ?? "General",
                catalog?.Subsystem ?? "Unknown",
                catalog?.HebrewDescription ?? incident.ErrorMessage,
                incident.CaseNumber,
                catalog?.ResolutionPlaybook,
                incident.Details?.StackTrace,
                incident.Details?.ClientCodeLocationFilePath,
                incident.Details?.ClientCodeLocationLine,
                codeLocationRef,
                azureServiceHealthSummary,
                deployContextSummary,
                incident.IsResolved,
                incident.ResolutionNotes,
                incident.OccurrencesCount,
                incident.LastSeenAt,
                forceRefresh: false,
                ct: CancellationToken.None);

            incident.Details!.AutoRcaReport = report;
            incident.Details!.AutoRcaReportGeneratedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "כשל בהרצה אוטומטית של סוכן ה-AI עבור תקרית {IncidentId} - התקרית עצמה תקינה, רק בלי דוח אוטומטי", incidentId);
        }
    }

    // נקרא מ-IncidentsController.DiagnoseWithAgent אחרי חקירה *ידנית* מוצלחת
    // (לחיצה על "חקור") - שומר את הדוח באותו שדה בדיוק שבו נשמר דוח אוטומטי
    // (AutoRcaReport), כדי שלחיצה חוזרת על "חקור" על אותה תקרית תציג אותו
    // מיד במקום לשלם שוב ל-AI (ראו useAgentDiagnosis.ts בפרונט). כישלון
    // בשמירה לא אמור להפיל את התגובה למשתמש - הדוח כבר חזר אליו בכל מקרה,
    // זה רק "בונוס" של חיסכון בפעם הבאה
    public async Task SaveAgentReportAsync(long incidentId, string report, CancellationToken ct = default)
    {
        try
        {
            var details = await context.IncidentDetailPayloads
                .FirstOrDefaultAsync(d => d.IncidentId == incidentId, ct);
            if (details is null) return;

            details.AutoRcaReport = report;
            details.AutoRcaReportGeneratedAt = DateTime.UtcNow;
            await context.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "כשל בשמירת דוח חקירה ידנית עבור תקרית {IncidentId} - הדוח עדיין הוצג למשתמש, רק לא נשמר לפעם הבאה", incidentId);
        }
    }

    public async Task MarkAsResolvedAsync(long id, int? restrictToUserId = null, string? resolutionNotes = null, CancellationToken ct = default)
    {
        // שאילתת Where מפורשת (ולא FindAsync) כדי להבטיח שה-Global Query Filter
        // של ה-Tenant מוחל - כך תקרית של לקוח אחר תיחשב "לא נמצאה" ולא ניתנת לעדכון.
        // אותה הגנה כמו ב-GetIncidentByIdAsync: משתמש רגיל (restrictToUserId != null)
        // יכול לסגור רק תקרית שהוא עצמו בין המדווחים שלה, לא כל תקרית בטננט
        var incident = await context.SystemErrorIncidents
            .Include(i => i.Reporters)
            .FirstOrDefaultAsync(i => i.IncidentId == id, ct);

        if (incident is null || (restrictToUserId.HasValue && incident.Reporters.All(r => r.UserId != restrictToUserId.Value)))
        {
            throw new IncidentNotFoundException(id);
        }

        incident.IsResolved = true;
        incident.Status = IncidentStatus.Closed;
        incident.ResolvedAt = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(resolutionNotes))
        {
            incident.ResolutionNotes = resolutionNotes;
        }

        await context.SaveChangesAsync(ct);
    }

    private static IncidentResponseDto MapToResponseDto(SystemErrorIncident i, ErrorCatalog? catalog, IReadOnlyList<DeploymentRecord> deployments)
    {
        // תקריות שרת (.NET): נגזר מה-StackTrace הגולמי ב-StackTraceLocationParser.
        // תקריות צד-לקוח: הדפדפן כבר פיענח Source Map ושלח מיקום ישירות -
        // אין התנגשות בפועל בין השניים, אז עדיפות למה שהלקוח סיפק אם קיים
        var (serverCodeFile, serverCodeLine) = StackTraceLocationParser.ExtractFirstRepoFrame(i.Details?.StackTrace);
        var codeFile = i.Details?.ClientCodeLocationFilePath ?? serverCodeFile;
        var codeLine = i.Details?.ClientCodeLocationLine ?? serverCodeLine;
        var codeLocationRef = ResolveCodeLocationRef(codeFile, i.CreatedAt, deployments);

        return new(
            i.IncidentId,
            i.TenantId,
            i.ErrorCode,
            catalog?.Category ?? "General",
            catalog?.Subsystem ?? "Unknown",
            catalog?.SeverityLevel ?? IncidentSeverity.Medium,
            i.Status,
            catalog?.HebrewDescription ?? i.ErrorMessage,
            i.CaseNumber,
            i.ExternalReferenceId,
            i.ClientStationId,
            i.UserId,
            i.ErrorMessage,
            catalog?.ResolutionPlaybook,
            RecommendedAction: null,
            RootCauseSummary: null,
            i.IsResolved,
            i.OccurrencesCount,
            i.CreatedAt,
            i.LastSeenAt,
            i.LastOpenedAt,
            i.ResolvedAt,
            i.ResolutionNotes,
            i.Details?.RawPayload,
            i.Details?.StackTrace,
            codeFile,
            codeLine,
            codeLocationRef,
            AutoRcaReport: i.Details?.AutoRcaReport,
            AutoRcaReportGeneratedAt: i.Details?.AutoRcaReportGeneratedAt,
            i.LastSpikeAt,
            i.LastTraceId,
            i.Reporters
                .OrderByDescending(r => r.LastSeenAt)
                .Select(r => new IncidentReporterDto(r.UserId, r.User.FullName, r.User.Role, r.OccurrenceCount, r.LastSeenAt))
                .ToList()
        );
    }

    // "main" כברירת מחדל - אין דיפלוי מתועד (תקרית ישנה מלפני התכונה הזו,
    // או שאין בכלל מיקום קוד). אחרת, הדיפלוי האחרון של אותה קומפוננטה
    // (backend/frontend, נגזר מקידומת הנתיב) שהיה חי *לפני או בדיוק ב*-
    // CreatedAt של התקרית - זה מה שבאמת היה בפרודקשן כשהתקרית נוצרה,
    // לא מה ש-main מצביע עליו היום (שעלול כבר להיות שונה)
    private static string ResolveCodeLocationRef(string? codeFile, DateTime incidentCreatedAt, IReadOnlyList<DeploymentRecord> deployments)
    {
        if (string.IsNullOrWhiteSpace(codeFile)) return "main";

        var component = codeFile.StartsWith("backend/", StringComparison.Ordinal) ? "backend"
            : codeFile.StartsWith("frontend/", StringComparison.Ordinal) ? "frontend"
            : null;
        if (component is null) return "main";

        var match = deployments
            .Where(d => d.Component == component && d.DeployedAt <= incidentCreatedAt)
            .OrderByDescending(d => d.DeployedAt)
            .FirstOrDefault();

        return match?.CommitSha ?? "main";
    }
}
