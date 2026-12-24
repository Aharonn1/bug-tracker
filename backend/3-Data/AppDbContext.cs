using System.Reflection;
using Microsoft.EntityFrameworkCore;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Tenancy;

namespace MyBackendApi.Data;

public class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ICurrentTenantProvider tenantProvider,
    ICurrentUserProvider currentUserProvider) : DbContext(options)
{
    public DbSet<BugReport> BugReports => Set<BugReport>();
    public DbSet<ErrorCatalog> ErrorCatalogs => Set<ErrorCatalog>();
    public DbSet<SystemErrorIncident> SystemErrorIncidents => Set<SystemErrorIncident>();
    public DbSet<IncidentDetailPayload> IncidentDetailPayloads => Set<IncidentDetailPayload>();
    public DbSet<IncidentHourlyCount> IncidentHourlyCounts => Set<IncidentHourlyCount>();
    public DbSet<User> Users => Set<User>();

    // בכוונה בלי HasQueryFilter - רשומת תפעול/אמינות חוצת-לקוחות, לא נתון
    // עסקי מבודד-לקוח. הגישה מוגבלת ל-SiteAdmin ברמת ה-Controller בלבד
    public DbSet<FailedIncidentIngestion> FailedIncidentIngestions => Set<FailedIncidentIngestion>();

    // התור הקבוע של דיווחים שממתינים לעיבוד - אותה סיבה
    public DbSet<PendingIncidentReport> PendingIncidentReports => Set<PendingIncidentReport>();

    // אותה סיבה בדיוק - ביקורת/הגנת אבטחה חוצת-לקוחות, לא מבודדת-לקוח
    public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>();
    public DbSet<BlockedIpAddress> BlockedIpAddresses => Set<BlockedIpAddress>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    // שוב אותה סיבה - לוג תפעולי חוצה-לקוחות (ראו הסבר ב-AzureAlertOccurrence)
    public DbSet<AzureAlertOccurrence> AzureAlertOccurrences => Set<AzureAlertOccurrence>();

    public DbSet<AzureHealthNarrative> AzureHealthNarratives => Set<AzureHealthNarrative>();

    // אותה סיבה שוב - לוג תפעולי חוצה-לקוחות (ראו הסבר ב-DeploymentRecord)
    public DbSet<DeploymentRecord> DeploymentRecords => Set<DeploymentRecord>();

    // אותה סיבה שוב - מידע חוצה-לקוחות (ראו הסבר ב-ClaudeCodeDigest)
    public DbSet<ClaudeCodeDigest> ClaudeCodeDigests => Set<ClaudeCodeDigest>();

    // יומן ביקורת לקריאות כלי MCP - בניגוד לכל היומנים התפעוליים למעלה,
    // זה *כן* מקבל HasQueryFilter למטה (ראו הסבר מלא ב-McpToolCallLog)
    public DbSet<McpToolCallLog> McpToolCallLogs => Set<McpToolCallLog>();

    // חשוף כ-property על ה-Context עצמו (ולא כקריאה ישירה ל-tenantProvider בתוך ה-lambda)
    // כי כך EF Core יודע לתרגם את ה-Global Query Filter למשתנה שמוערך בזמן ריצת השאילתה
    public string CurrentTenantId => tenantProvider.TenantId;

    // SiteAdmin עוקף את בידוד ה-TenantId בכוונה (רואה את כל הלקוחות) - false
    // כברירת מחדל בתוך ה-Background Worker (אין שם HttpContext), כך שההתנהגות
    // שם לא משתנה בכלל, רק נתיבי בקשה עם HttpContext עשויים לעקוף
    public bool CurrentUserIsSiteAdmin => currentUserProvider.IsSiteAdmin;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // טוען אוטומטית את כל ה-Configurations מה-Assembly בלי ללכלך את ה-Context
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // Global Query Filter - מונע דליפת מידע בין לקוחות (Multi-Tenancy): כל שאילתת
        // קריאה על ישויות עם TenantId תסונן אוטומטית ללקוח הנוכחי, בלי אפשרות "לשכוח"
        // להוסיף את הסינון הזה ידנית במקום חדש בעתיד
        // SiteAdmin עוקף את הסינון (CurrentUserIsSiteAdmin) בכוונה - מנהל-על
        // חוצה-לקוחות שצריך לראות תקריות מכל הלקוחות, לא רק מהלקוח שלו
        modelBuilder.Entity<SystemErrorIncident>().HasQueryFilter(e => e.TenantId == CurrentTenantId || CurrentUserIsSiteAdmin);
        modelBuilder.Entity<BugReport>().HasQueryFilter(e => e.TenantId == CurrentTenantId || CurrentUserIsSiteAdmin);

        // IncidentDetailPayload אין לו TenantId משלו, אבל הוא הצד "החובה" ביחס 1:1
        // עם SystemErrorIncident שכבר מסונן - בלי סינון תואם כאן EF Core מזהיר
        // (ותיעודית ממליץ) שאפשר לקבל תוצאות לא עקביות בטעינת הניווט ביניהם
        modelBuilder.Entity<IncidentDetailPayload>().HasQueryFilter(d => d.Incident.TenantId == CurrentTenantId || CurrentUserIsSiteAdmin);

        // אותו הגיון כמו IncidentDetailPayload למעלה - IncidentReporter הוא הצד
        // "החובה" ביחס לתקרית המסוננת, וצריך סינון תואם
        modelBuilder.Entity<IncidentReporter>().HasQueryFilter(r => r.Incident.TenantId == CurrentTenantId || CurrentUserIsSiteAdmin);

        // משתמשים מסוננים לפי אותו header מהימן כמו שאר הישויות - כך שחיפוש
        // לפי אימייל בזמן login לא "יטעה" בין לקוחות שונים בעתיד. הבדיקה עצמה
        // (AuthService) חייבת להשתמש ב-IgnoreQueryFilters אם היא רצה בלי בקשת
        // HTTP פעילה (כרגע אינה, כך שאין בכך צורך)
        modelBuilder.Entity<Invitation>().HasQueryFilter(i => i.TenantId == CurrentTenantId || CurrentUserIsSiteAdmin);
        modelBuilder.Entity<User>().HasQueryFilter(u => u.TenantId == CurrentTenantId || CurrentUserIsSiteAdmin);

        // יומן קריאות-כלי-MCP - מבודד-לקוח כמו הישויות העסקיות למעלה (לא
        // חוצה-לקוחות כמו FailedIncidentIngestion/AzureAlertOccurrence),
        // ראו הסבר מלא ב-McpToolCallLog
        modelBuilder.Entity<McpToolCallLog>().HasQueryFilter(l => l.TenantId == CurrentTenantId || CurrentUserIsSiteAdmin);
    }
}