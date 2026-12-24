using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using MyBackendApi.Data;
using MyBackendApi.Exceptions;
using MyBackendApi.Models.DTOs.Ingestion;
using MyBackendApi.Models.Entities;

namespace MyBackendApi.Services.Queues;

// תור קבוע בטבלת PendingIncidentReports. QueueIncidentAsync חוזר רק אחרי
// שהדיווח נשמר, ולכן מה שקיבל 202 שורד הפעלה מחדש ונפילה של המסד.
// Singleton שפותח scope לכל פעולה, כי AppDbContext הוא Scoped
public class IncidentQueue(IServiceScopeFactory scopeFactory)
{
    // קצר מ-EnableRetryOnFailure (עד כדקה): עדיף 503 מהיר, שהשולח יודע לנסות
    // אחריו שוב, מבקשה שתופסת מקום בתקרת הבקשות המקבילות בזמן שהמסד למטה
    private static readonly TimeSpan EnqueueTimeout = TimeSpan.FromSeconds(5);

    // אחרי כשל דוחים מיד במשך כמה שניות, כדי שמאות דיווחים שממתינים לא יחכו
    // כל אחד את מלוא ה-EnqueueTimeout בזמן שהמסד למטה
    private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromSeconds(5);
    private long _pausedUntil;

    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);

    // רק "יש משהו חדש" כדי לא להמתין לבדיקה התקופתית - הדיווחים עצמם ב-DB
    private readonly Channel<bool> _signal = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public async Task QueueIncidentAsync(CreateIncidentDto incident, CancellationToken ct = default)
    {
        if (Environment.TickCount64 < Interlocked.Read(ref _pausedUntil))
        {
            throw new IncidentQueueUnavailableException(new TimeoutException("כשל שמירה לפני רגע"));
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(EnqueueTimeout);

        try
        {
            using var scope = scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            context.PendingIncidentReports.Add(new PendingIncidentReport { DtoJson = JsonSerializer.Serialize(incident with { ReceivedAt = DateTime.UtcNow }) });
            await context.SaveChangesAsync(timeoutCts.Token);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Interlocked.Exchange(ref _pausedUntil, Environment.TickCount64 + (long)PauseAfterFailure.TotalMilliseconds);
            throw new IncidentQueueUnavailableException(ex);
        }

        _signal.Writer.TryWrite(true);
    }

    // תפיסה אטומית: READPAST מדלג על שורות ששרת אחר תופס ברגע זה, כך שכמה
    // שרתים מושכים מאותו תור בלי להמתין זה לזה. READCOMMITTEDLOCK נדרש כדי
    // ש-READPAST יהיה חוקי כש-READ_COMMITTED_SNAPSHOT דלוק (ברירת המחדל ב-Azure SQL)
    public async Task<List<PendingIncidentReport>> ClaimBatchAsync(int batchSize, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var lockedUntil = now.Add(LeaseDuration);

        return await context.PendingIncidentReports
            .FromSql($"""
                WITH batch AS (
                    SELECT TOP ({batchSize}) *
                    FROM PendingIncidentReports WITH (UPDLOCK, READPAST, ROWLOCK, READCOMMITTEDLOCK)
                    WHERE LockedUntil IS NULL OR LockedUntil < {now}
                    ORDER BY Id
                )
                UPDATE batch SET LockedUntil = {lockedUntil}
                OUTPUT inserted.Id, inserted.DtoJson, inserted.EnqueuedAt, inserted.LockedUntil
                """)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    // בכיבוי מסודר מחזירים מיד את מה שנתפס ולא עובד, במקום לחכות שהתוקף יפוג
    public async Task ReleaseAsync(IReadOnlyCollection<long> ids, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await context.PendingIncidentReports
            .Where(p => ids.Contains(p.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.LockedUntil, (DateTime?)null), ct);
    }

    public async Task WaitForWorkAsync(TimeSpan maxWait, CancellationToken ct)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(maxWait);
        try
        {
            await _signal.Reader.ReadAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // עבר הזמן בלי אות - בודקים בכל זאת: אולי שרת אחר נפל והשאיר עבודה
        }
    }
}
