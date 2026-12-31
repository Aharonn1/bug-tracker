using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MyBackendApi.Data;
using MyBackendApi.Middleware;
using MyBackendApi.Services.Agent;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Core;
using MyBackendApi.Services.Deduplication;
using MyBackendApi.Services.Diagnostics;
using MyBackendApi.Services.Interfaces;
using MyBackendApi.Services.Mcp;
using MyBackendApi.Services.Notifications;
using MyBackendApi.Services.Plugins;
using MyBackendApi.Services.Queues;
using MyBackendApi.Services.Realtime;
using MyBackendApi.Services.Tenancy;

var builder = WebApplication.CreateBuilder(args);

// ==========================================
// 0. Forwarded Headers - עדיין נדרש בשביל XForwardedProto (זיהוי HTTPS
// מאחורי ה-proxy הפנימי של Azure App Service). X-Forwarded-For *לא* משמש
// יותר כמקור אמון לשום החלטת אבטחה (Rate Limiting, חסימת IP) - הוא כותרת
// רגילה שכל לקוח חיצוני יכול לשלוח בעצמו, ואומת אמפירית שזה מאפשר לעקוף
// גם הגבלת-קצב וגם חסימת IP (אותה בקשה בדיוק, עם X-Forwarded-For שונה,
// עברה חסימה פעילה). ל-IP אמיתי ובלתי-ניתן-לזיוף משתמשים ב-X-Client-IP
// (ראו TrustedClientIp.cs) - כותרת שה-Front End Role של Azure App Service
// עצמו קובע ברמת הפלטפורמה ותמיד דורס, בניגוד ל-X-Forwarded-For
// ==========================================
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

// ==========================================
// 0.25 גודל בקשה מקסימלי - ברירת המחדל של Kestrel היא 30MB, נדיב בהרבה
// ממה שה-API הזה בפועל צריך (JSON בלבד, אין העלאת קבצים בשום endpoint).
// רלוונטי במיוחד ל-endpoints האנונימיים (webhook/ingest) שפתוחים בלי
// אימות - בלי תקרה הדוקה יותר, גוף בקשה ענק הוא וקטור DoS זול (עומס
// רשת/זיכרון) שלא עובר דרך שום הגנה אחרת שכבר יש (Rate Limiting סופר
// בקשות, לא בייטים)
// ==========================================
const long MaxRequestBodyBytes = 2 * 1024 * 1024; // 2MB
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = MaxRequestBodyBytes;

    // AddServerHeader=false מוריד את ה-"Server: Kestrel" מכל תגובה - לא חור
    // אבטחה בפני עצמו, אבל זה fingerprinting חינמי לתוקף (מגלה בדיוק על
    // איזו טכנולוגיה הוא עובד). הסרה היא שינוי קונפיגורציה בלבד, אפס עלות
    // ביצועים - לא עוד בדיקה שרצה per-request, פשוט דילוג על הוספת header
    options.AddServerHeader = false;
});

// ==========================================
// 0.5 Rate Limiting - שני סוגי הגנה שונים, לא רק אחד:
//
// 1) לפי-IP (SlidingWindow) - מונע מגורם בודד להציף את המערכת. לא עוזר
//    נגד עומס אמיתי ומבוזר (למשל 100 משרדים שונים, כל אחד עם כמה בקשות
//    בודדות בדקה - אף אחד מהם לא חוצה את הסף, אבל ביחד הם כן מציפים את
//    ה-App Service שרץ כרגע על ליבת CPU בודדת).
//
// 2) Concurrency גלובלי (לא מפוצל, חל על כל הבקשות ביחד) - זה מה שבאמת
//    עונה על "עומס אמיתי": מגביל כמה בקשות מטופלות *בו-זמנית* בפועל, לא
//    משנה מאיזה IP. מעבר לתקרה, בקשות ממתינות בתור קצר (QueueLimit) ואז
//    נדחות עם 503 מיידי - "אני עמוס, נסה שוב" - במקום להיתקע 6-13 שניות
//    ואז להיכשל ממילא כמו שראינו בבדיקות העומס. RateLimiting:GlobalConcurrency
//    ב-config כדי שאפשר יהיה להעלות את זה מאוחר יותר בלי שינוי קוד, כש-
//    ה-App Service ישודרג מ-Basic B1 (ליבה אחת) ל-tier עם יותר קיבולת
// ==========================================
var globalConcurrencyLimit = builder.Configuration.GetValue<int?>("RateLimiting:GlobalConcurrency") ?? 60;

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    static string ClientKey(HttpContext ctx) => TrustedClientIp.Resolve(ctx);

    var perIpLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => ReportRateLimits.IsSignedInReport(ctx)
        ? RateLimitPartition.GetNoLimiter("signed-in-report") // נספר לפי משתמש ומשרד
        : RateLimitPartition.GetSlidingWindowLimiter(ClientKey(ctx), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 300,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 4,
            QueueLimit = 0,
        }));

    var concurrencyLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => ctx.Request.Path.StartsWithSegments("/hubs")
        // חיבור זמן-אמת הוא בקשה אחת שנשארת פתוחה כל עוד הטאב פתוח. בלי ההחרגה,
        // 60 טאבים פתוחים תפסו את כל התקרה והשרת הפסיק לענות לכולם
        ? RateLimitPartition.GetNoLimiter("realtime")
        : ReportRateLimits.ConcurrencyPartition(ctx) ?? SignInRateLimits.ConcurrencyPartition(ctx) ?? RateLimitPartition.GetConcurrencyLimiter("global", _ => new ConcurrencyLimiterOptions
        {
            PermitLimit = globalConcurrencyLimit,
            QueueLimit = 20,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        }));

    // כולם חייבים לאשר - הבקשה נדחית אם היא עוברת אחד מהספים
    options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
        perIpLimiter, ReportRateLimits.CreateSignedInLimiter(), concurrencyLimiter);

    // מחמירה יותר - login/register (הגנת brute-force על סיסמאות)
    options.AddPolicy(SignInRateLimits.PolicyName, ctx =>
        RateLimitPartition.GetSlidingWindowLimiter(ClientKey(ctx), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 2,
            QueueLimit = 0,
        }));

    // ingest פתוח בלי אימות בכוונה (ראו הערה ב-IncidentsController), אז דיווח
    // אנונימי מקבל תקרה משלו לפי IP. דיווח של משתמש מחובר נספר ב-GlobalLimiter
    options.AddPolicy(ReportRateLimits.PolicyName, ReportRateLimits.AnonymousPolicy);

    // כל בדיקת מהירות שולחת עד 8 חלקים של עד 2MB. מספיק לכמה עובדים מאותו
    // משרד באותה דקה, בלי שמישהו יציף את השרת בהעלאות
    // בהורדה המכסה גבוהה יותר, כי גם המעקב החי מוריד קובץ קטן כל 10 שניות
    foreach (var (policy, perMinute) in new[] { ("upload-test", 60), ("download-test", 120) })
    {
        options.AddPolicy(policy, ctx =>
            RateLimitPartition.GetSlidingWindowLimiter(ClientKey(ctx), _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = perMinute,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 4,
                QueueLimit = 0,
            }));
    }

    // חקירת-AI (RcaAgentService) - בניגוד לכל שאר ה-API, כל קריאה כאן עולה
    // כסף אמיתי ב-Azure OpenAI (ועוד 2 שליפות GitHub). המגבלה הגלובלית
    // למעלה מגינה על עומס-שרת, לא על עלות - בלי תקרה ייעודית, לחיצות חוזרות
    // (בטעות או בזדון) על "חקור" היו עלות בלתי-מוגבלת. המטמון ב-RcaAgentService
    // כבר מטפל בחזרה על אותה תקרית בדיוק; זה כאן מגן על הרבה תקריות שונות ברצף
    options.AddPolicy("ai-investigate", ctx =>
        RateLimitPartition.GetSlidingWindowLimiter(ClientKey(ctx), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(5),
            SegmentsPerWindow = 2,
            QueueLimit = 0,
        }));

    // כלי MCP (ראו סעיף 8 למטה) - במתכוון *לא* משתמשים ב-"ai-investigate" כאן:
    // המגבלה החמורה שם קיימת כי כל קריאה שם עולה כסף אמיתי ב-Azure OpenAI.
    // קריאת כלי MCP היא שליפת-מידע בלבד (שאילתת SQL רגילה) - ה-AI שבאמת
    // "עולה כסף" הוא עוזר ה-AI *של הלקוח* (Claude/ChatGPT וכו'), לא שלנו, אז
    // אין כאן שיקול עלות-לקריאה בכלל, רק הגנת עומס-שרת רגילה. 60 בקשות בדקה
    // למשתמש מאומת נדיב מספיק לשיחה טבעית עם עוזר AI (שאלה-תשובה, אולי כמה
    // כלים ברצף לכל שאלה) בלי לפתוח פתח לשימוש-לרעה (למשל לופ שמריץ את הכלי
    // הזה אלפי פעמים בדקה כניסיון לסקור/לגרד את כל נתוני הלקוח)
    options.AddPolicy("mcp-tools", ctx =>
        RateLimitPartition.GetSlidingWindowLimiter(ClientKey(ctx), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 4,
            QueueLimit = 0,
        }));
});

// ==========================================
// 1. הגדרת CORS - מוגבל לרשימת origins מפורשת (Cors:AllowedOrigins ב-App
// Settings), לא AllowAnyOrigin גורף. origin פתוח לגמרי מאפשר לכל אתר באינטרנט
// לשלוח בקשות XHR/fetch ל-API הזה (עם קרדנציאלס שהם עצמם מחזיקים, לא שלנו -
// אין פה cookies אז זה לא CSRF קלאסי, אבל זו עדיין פרצה מיותרת ללא שום תועלת
// עבור API שמשרת origin יחיד ידוע). הנפילה ל-AllowAnyOrigin מוגבלת ל-
// Development בלבד - לא "אם לא מוגדר", כמו שהיה קודם: fallback על חוסר
// הגדרה היה "fail open" שקט - אם Cors:AllowedOrigins יימחק/יתרוקן בטעות
// בפרודקשן (App Setting שנמחק, טעות הקלדה בשם), האתר היה נפתח ל-CORS גורף
// בלי שום אזהרה. עכשיו זה "fail loud": בכל סביבה שאינה Development, רשימה
// ריקה גורמת לקריסה מיידית בעליית השרת במקום לנחש בשקט
// ==========================================
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

if (allowedOrigins.Length == 0 && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "חסר Cors:AllowedOrigins בהגדרות השרת - חובה מחוץ לסביבת Development, כדי לא ליפול בשקט ל-CORS פתוח לכל מקור");
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            // AllowCredentials נדרש כאן בפועל - לקוח SignalR שולח את בקשת
            // ה-negotiate עם credentials: 'include' כברירת מחדל (גם בלי
            // cookies בפועל, רק JWT ב-accessTokenFactory). בלי זה הדפדפן
            // חוסם את ה-preflight: "Access-Control-Allow-Credentials... must
            // be 'true'" - ולכן SignalR נכשל תמיד ב-production, גם כש-origin
            // עצמו כן ברשימה המותרת. מותר להוסיף AllowCredentials רק כש-יש
            // origins מפורשים (לא AllowAnyOrigin) - השילוב ההפוך אסור ב-CORS
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyMethod()
                  .AllowAnyHeader()
                  .AllowCredentials();
        }
        else
        {
            // מגיעים לכאן רק ב-Development (נאכף למעלה) - נוחות לפיתוח מקומי
            policy.AllowAnyOrigin()
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        }
    });
});

// ==========================================
// 1.5 Response Compression - משתלם במיוחד ללקוחות על רשת חלשה/סלולרית
// (בדיוק המשתמשים שדיווחו על איטיות): JSON דחוס במקום גולמי. EnableForHttps
// מופעל בכוונה למרות שברירת המחדל כבויה (היסטורית, הגנה מפני BREACH) -
// כאן זה בטוח כי אין בתגובות סוד (כמו CSRF token) שמוחזר יחד עם קלט
// שמוזן ע"י התוקף - אימות כאן הוא Bearer JWT, לא cookie+CSRF-in-body
// ==========================================
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});

// ==========================================
// 2. קונטרולרים וטיפול בשגיאות Enterprise (RFC 7807)
// ==========================================
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        // שדות null לא נכתבים בכלל במקום "fieldName":null מפורש - חוסך בייטים
        // בכל תגובה, בולט במיוחד ב-DTOs עם הרבה שדות nullable (כמו תקריות).
        // בטוח: קוד הלקוח כבר בודק falsy (!value), לא === null במפורש, על
        // כל השדות הרלוונטיים שחוזרים מה-API (אומת לפני השינוי)
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.JsonSerializerOptions.Converters.Add(new UtcDateTimeConverter());
    });

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// AddApplicationInsightsTelemetry() קורס (exit code 134) על Azure App Service Linux
// כשאין connection string מוגדר - מאומת ישירות מול הפלטפורמה. מפעילים רק כשיש בפועל
// מה להתחבר אליו (מקומית - דרך User Secrets; ב-Azure - כשיוגדר Application Setting)
if (!string.IsNullOrEmpty(builder.Configuration["ApplicationInsights:ConnectionString"]))
{
    builder.Services.AddApplicationInsightsTelemetry();
}

// ==========================================
// 3. מסד נתונים - Entity Framework Core
// ==========================================

// Max Pool Size מוגדר כאן בקוד, לא תלוי במה שמוגדר (או לא מוגדר) ב-connection
// string השמור ב-Key Vault - כך שגם כשיום אחד נשדרג את ה-SQL tier כדי להחזיק
// יותר עומס, אף אחד לא יצטרך לזכור לערוך את הסוד כדי להרים גם את התקרה בצד
// הלקוח (ADO.NET מגביל ל-100 כברירת מחדל, מספיק קטן שהוא עלול להיות הצוואר
// בקבוק הבא אחרי שה-DB כבר לא)
var connectionStringBuilder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(
    builder.Configuration.GetConnectionString("DefaultConnection"))
{
    MaxPoolSize = 200,
};

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        connectionStringBuilder.ConnectionString,
        sqlOptions => sqlOptions.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(30),
            errorNumbersToAdd: null)));

// בדיקת בריאות שכוללת גם חיבור בפועל ל-DB - Azure App Service (feature חינמי בכל
// ה-tiers) יכול לבדוק נתיב זה תדיר ולהחליף אוטומטית instance תקוע, בלי שנצטרך
// לגלות ידנית שקרה crash loop כמו שקרה לנו היום
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>();

// ==========================================
// 4. שכבת שירותי הליבה (Core Services & Interfaces)
// ==========================================
builder.Services.AddScoped<IBugService, BugService>();
builder.Services.AddScoped<IIncidentService, IncidentService>();
builder.Services.AddScoped<IIncidentNotificationService, IncidentNotificationService>();
builder.Services.AddSingleton<IncidentAlertQueue>();
builder.Services.AddSingleton<IIncidentAlertSender, SendGridIncidentAlertSender>();
builder.Services.AddScoped<IUserDirectoryService, UserDirectoryService>();
builder.Services.AddScoped<IFailedIncidentService, FailedIncidentService>();
builder.Services.AddScoped<ILoginSecurityService, LoginSecurityService>();

// IMemoryCache (Singleton, מובנה ב-ASP.NET Core) + העטיפה מעליו ל-ErrorCatalogs
// (Scoped כי תלוי ב-AppDbContext) - ראו הסבר מלא ב-ErrorCatalogCacheService
builder.Services.AddMemoryCache();
builder.Services.AddScoped<ErrorCatalogCacheService>();
builder.Services.AddScoped<TelemetryAnalysisService>();
builder.Services.AddSingleton<OpsInsightsService>();
builder.Services.AddSingleton<AzureResourceMetricsReader>();
builder.Services.AddSingleton<AzureSqlMetricsService>();
builder.Services.AddSingleton<AzureAppServiceMetricsService>();
builder.Services.AddSingleton<AzureServiceHealthReader>();
builder.Services.AddSingleton<AzureResourceHealthReader>();
// Scoped (לא Singleton כמו שכניה למעלה) - תלוי ב-AppDbContext שעצמו Scoped,
// Singleton כאן היה גורם ל-captive dependency
builder.Services.AddScoped<AzureAlertOccurrenceService>();
builder.Services.AddScoped<DeploymentHistoryService>();

// זיהוי הלקוח (Tenant) הנוכחי מתוך ה-header של הבקשה - נדרש עבור ה-Global Query
// Filter ב-AppDbContext שמבדיל בין לקוחות שונים
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentTenantProvider, HttpContextTenantProvider>();

// ==========================================
// 4.5. הזדהות משתמשים - JWT (לא Cookies, כי ה-frontend וה-backend רצים על
// שני דומיינים שונים: Static Web App מול App Service)
// ==========================================
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ICurrentUserProvider, HttpContextCurrentUserProvider>();

var jwtSecretKey = builder.Configuration["Jwt:SecretKey"];
if (!string.IsNullOrEmpty(jwtSecretKey))
{
    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "BugReportsApi",
                ValidAudience = builder.Configuration["Jwt:Audience"] ?? "BugReportsClient",
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecretKey))
            };

            // חיבור WebSocket מהדפדפן לא יכול לשאת Authorization header בזמן
            // ה-handshake - זו הסיבה שה-SignalR client שולח את הטוקן כ-query
            // string במקום (accessTokenFactory). רק עבור נתיב ה-hub עצמו -
            // שאר ה-API ממשיך לדרוש Authorization header רגיל כרגיל
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];
                    if (!string.IsNullOrEmpty(accessToken) &&
                        context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    {
                        context.Token = accessToken;
                    }
                    return Task.CompletedTask;
                }
            };
        });
}

// ==========================================
// 4.6. עדכוני זמן-אמת (push) - תוספת לצד הפולינג הקיים, לא תחליף מלא.
// שלב ראשון מתארח ישירות על ה-App Service הקיים (בלי Azure SignalR Service
// חיצוני) - מספיק כל עוד זה instance בודד. אם בעתיד יידרש scale-out לכמה
// instances, זה המקום היחיד שצריך להוסיף AddAzureSignalR(connectionString) -
// שינוי קונפיגורציה, לא שינוי ב-Hub/בפרונט
builder.Services.AddSignalR();
builder.Services.AddScoped<IncidentPushNotifier>();

// ==========================================
// 5. תשתית High-Throughput Ingestion & Deduplication
// ==========================================
builder.Services.AddSingleton<IncidentQueue>();
builder.Services.AddSingleton<ErrorDeduplicationService>();
// לפני IncidentIngestionWorker: שירותים נעצרים בסדר הפוך, וזה צריך להיעצר אחריו
builder.Services.AddHostedService<IncidentAlertWorker>();
builder.Services.AddHostedService<IncidentIngestionWorker>();

// יומן זיכרון-בלבד לתקריות "אין גישה ל-DB" - ראו הערה ב-DbOutageLog.cs.
// חייב Singleton כדי לשרוד בין בקשות; ה-Worker מנסה "לפרוק" אותו ל-DB
// תקופתית ברגע שהחיבור חוזר
builder.Services.AddSingleton<DbOutageLog>();
builder.Services.AddHostedService<DbOutageFlushWorker>();

// סוריקה תקופתית על FailedIncidentIngestions (Dead-Letter) - ראו הערה
// ב-FailedIncidentRetryWorker.cs
builder.Services.AddHostedService<FailedIncidentRetryWorker>();

// ==========================================
// 6. שירותי סוכן AI וכלי חקירה - RcaAgentService פונה ל-Azure OpenAI ישירות
// דרך HTTP (לא דרך Semantic Kernel), ולכן אין כאן רישום Kernel. המעבר
// מ-OpenAI הציבורי ל-Azure OpenAI נעשה כדי שנתוני תקריות (כולל שמות מערכות
// ממשלתיות) לא יצאו מגבולות ה-tenant של Azure
// ==========================================
builder.Services.AddHttpClient();
builder.Services.AddScoped<DiagnosticPlugins>();
builder.Services.AddScoped<IRcaAgentService, RcaAgentService>();
builder.Services.AddScoped<AzureHealthNarrativeService>();
builder.Services.AddScoped<AzureLiveHealthNarrativeService>();

// בדיקה יומית ברקע אם יש שבוע-עדכון חדש ב-Claude Code (code.claude.com/
// docs/en/whats-new.md) - ראו ClaudeCodeUpdateCheckWorker/ClaudeCodeUpdateCheckerService
builder.Services.AddScoped<ClaudeCodeUpdateCheckerService>();
builder.Services.AddHostedService<ClaudeCodeUpdateCheckWorker>();

builder.Services.AddSingleton<InternetProviderDirectory>();
builder.Services.AddHostedService<InternetProviderListWorker>();
builder.Services.AddScoped<InternetCheckService>();
builder.Services.AddHostedService<InternetCheckCleanupWorker>();

// ==========================================
// 7. HSTS - תצורה מפורשת
// ==========================================
// בלי קונפיגורציה מפורשת, UseHsts() למטה משתמש ב-MaxAge ברירת המחדל של
// ASP.NET Core - 30 יום בלבד. זה מתחת לסף שדורג SSL Labs בשביל ציון A+
// (נדרש בסביבות 180 יום ומעלה) - נבדק בפועל: הבקאנד קיבל A, הפרונטנד
// (עם max-age=31536000, שנה אחת, בקובץ staticwebapp.config.json) קיבל A+.
// 365 יום כאן כדי להתאים לאותו ערך בדיוק משני הצדדים
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
    // preload - מאפשר הגשת מועמדות לרשימת ה-HSTS Preload המובנית בדפדפנים
    // (hstspreload.org), כך שגם ביקור ראשון-אי-פעם באתר (שעדיין לא ראה
    // את header ה-HSTS בתגובה קודמת) כבר נאכף ל-HTTPS בלבד מראש. לא עושה
    // כלום לבד - עדיין צריך להגיש את הדומיין ידנית ל-hstspreload.org כדי
    // שזה ייכנס בפועל לרשימה, אבל ה-header חייב לכלול את הדגל הזה כתנאי סף
    options.Preload = true;
});

// ==========================================
// 8. שרת MCP (Model Context Protocol) - שלב 1 מתוך 2. מאפשר לעוזר AI חיצוני
// של הלקוח (Claude, ChatGPT וכו', מחובר כ-"custom connector") לשאול שאלות
// על התקריות של המשרד שלו, קריאה-בלבד (ראו IncidentMcpTools - אין שום כלי
// כותב/משנה נתונים בשלב הזה, בכוונה).
//
// אימות: *אין* מערכת הזדהות חדשה כאן. ה-endpoint ש-MapMcp יוצר למטה הוא
// endpoint רגיל לכל דבר באותו Pipeline כמו כל Controller - .RequireAuthorization()
// (בפייפליין למטה) אוכף את אותו JWT Bearer שכל שאר ה-API הזה כבר דורש.
// הלקוח מדביק טוקן JWT קיים כ-Bearer token בהגדרת ה-connector בצד עוזר ה-AI -
// ידני/טכני בכוונה לשלב 1 הזה. שלב 2 (עתידי, לא בהיקף הזה) יחליף את זה
// ב-OAuth2+PKCE מול Microsoft Entra ID לחיבור "לחיצה אחת" בלי להדביק טוקן ידנית.
//
// בידוד הלקוחות: "מגיע בחינם" מה-Global Query Filter הקיים ב-AppDbContext
// (ראו הערה מלאה ב-IncidentMcpTools) - בלי שום קוד בידוד נוסף/ייעודי ל-MCP.
//
// Stateless=true: כל קריאת כלי היא בקשת HTTP POST עצמאית (בלי session
// מצב-שרת בין קריאות) - תואם לאופי ה-API הזה (Stateless מעצם הגדרתו, כל
// Controller אחר כבר כך), ופשוט יותר לתפעול/scale-out מול session-based
builder.Services.AddScoped<McpAuditLogger>();
builder.Services.AddScoped<IncidentMcpTools>();

builder.Services.AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true)
    .WithTools<IncidentMcpTools>();

var app = builder.Build();

// ==========================================
// 7. Request Pipeline Configuration
// ==========================================
app.UseExceptionHandler();

// ראשון בצינור בכוונה - כל middleware אחרי זה צריך לראות את ה-IP האמיתי של
// הלקוח, לא את זה של ה-proxy הפנימי של Azure
app.UseForwardedHeaders();

// HSTS - מורה לדפדפן לזכור "דבר עם השרת הזה רק ב-HTTPS" לטווח ארוך, כך
// שגם אם מישהו ינסה (בטעות או בזדון, למשל Wi-Fi ציבורי עוין) לשלוח אותו
// ל-HTTP, הדפדפן עצמו יסרב ולא ישלח את הבקשה כלל. לא ב-Development כי שם
// אין תעודת HTTPS תקפה מקומית
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// מפנה כל בקשת HTTP ל-HTTPS - הגנה ברמת הקוד שלא תלויה בהגדרת "HTTPS Only"
// ב-Azure Portal (שגם היא כדאי שתהיה דלוקה, אבל לא לסמוך רק עליה)
app.UseHttpsRedirection();

// חייב לרוץ לפני כל middleware שכותב את גוף התגובה (MapControllers למטה) -
// זה מה שבאמת דוחס את ה-JSON היוצא
app.UseResponseCompression();

// כמה Security Headers בסיסיים וחינמיים - לא תלויים ב-tier או בשירות נוסף:
// X-Content-Type-Options מונע מהדפדפן "לנחש" Content-Type שונה ממה שהשרת
// הצהיר (שימש בעבר להברחת סקריפטים דרך קבצים שהוצהרו כ-text/plain וכו').
// X-Frame-Options מונע הטמעת ה-API/Swagger בתוך iframe באתר זר (clickjacking).
// Referrer-Policy מונע מה-URL המלא (כולל פרמטרים בשאילתה) לדלוף ל-origin
// חיצוני דרך כותרת ה-Referer בבקשות יוצאות.
// Permissions-Policy חוסם גישה לפיצ'רי דפדפן (מצלמה/מיקרופון/מיקום) - רלוונטי
// גם ל-API טהור, כי זה חוסם גם דפים חיצוניים שמטמיעים תגובה מה-API בצורה
// לא צפויה
app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("X-Frame-Options", "DENY");
    context.Response.Headers.Append("Referrer-Policy", "no-referrer");
    context.Response.Headers.Append("Permissions-Policy", "geolocation=(), microphone=(), camera=()");

    // CSP רק מחוץ ל-Development: Swagger UI (זמין רק ב-Development, ראו למטה)
    // טוען סקריפטים וסגנונות מוטבעים משלו שהמדיניות הזו הייתה חוסמת.
    // ב-production זה API טהור (JSON בלבד) שלעולם לא אמור לרנדר כלום
    // בדפדפן - default-src 'none' חוסם הכול בלי לשבור שום פונקציונליות אמיתית
    if (!app.Environment.IsDevelopment())
    {
        context.Response.Headers.Append("Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'");
    }

    await next();
});

// דוחה בקשות POST/PUT/PATCH עם גוף שה-Content-Type שלו הוא לא JSON, לפני
// שהן מגיעות ל-CORS/Rate Limiting/Auth/Model Binding - ה-API הזה כולו
// JSON בלבד (אין שום endpoint שמצפה ל-multipart/form-data או טופס). דחייה
// כאן זולה (בדיקת header, בלי לגעת ב-DB/רשת) ומונעת מגוף עם Content-Type
// מתוחכם/מזויף להמשיך הלאה ולעבוד מול לוגיקת ה-binding בכלל
app.Use(async (context, next) =>
{
    var method = context.Request.Method;
    var hasBody = context.Request.ContentLength is > 0 || context.Request.Headers.TransferEncoding.Count > 0;

    if (hasBody && (HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method)))
    {
        var contentType = context.Request.ContentType;
        if (string.IsNullOrEmpty(contentType) || !contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
            await context.Response.WriteAsJsonAsync(new { message = "Content-Type נדרש להיות application/json" });
            return;
        }
    }

    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowReactApp");

// אחרי UseAuthentication: מגבלת הדיווחים נשענת על ה-JWT המאומת. האימות הוא
// בדיקת חתימה בלבד (בלי DB), אז אין סיכון בכך שהוא רץ לפני המגבלה
app.UseAuthentication();

app.UseRateLimiter();

app.UseAuthorization();

// MapMcp חייב לבוא *אחרי* UseAuthentication/UseAuthorization (ראו סעיף 8
// למעלה) - אחרת ה-middleware שמאכלס את ה-JWT claims על HttpContext.User
// (שה-Global Query Filter של ה-Tenant תלוי בו) עדיין לא רץ כש-המזמין מגיע
// ל-endpoint. RequireRateLimiting("mcp-tools") - ראו ההערה המלאה על המדיניות
// הזו בסעיף 0.5 למעלה (לא "ai-investigate": שם עולה כסף אמיתי ב-Azure OpenAI
// לכל קריאה, כאן זו שליפת-מידע רגילה)
app.MapMcp("/mcp").RequireAuthorization().RequireRateLimiting("mcp-tools");

// GET/HEAD / ללא זה מחזיר 404 עם גוף ריק וללא Content-Type - מספיק חריג בשביל
// לגרום לכלי סריקה חיצוניים (כמו Mozilla HTTP Observatory) להיכשל לגמרי
// בניתוח במקום לתת ציון. זה endpoint מידע בלבד, לא קשור ל-API העסקי.
// MapGet לבדו רושם רק את הפועל GET - כלי סריקה ששולח HEAD כבדיקה מקדימה
// עדיין יקבל 405, לכן צריך לרשום את שני הפעלים במפורש
app.MapMethods("/", ["GET", "HEAD"], () => Results.Ok(new { service = "BugReports API", status = "ok" }));

app.MapHealthChecks("/health");
app.MapControllers();
app.MapHub<IncidentHub>("/hubs/incidents");

app.Run();
