using System.IO.Compression;
using System.Net;
using MyBackendApi.Services.Core;

namespace MyBackendApi.Services.Queues;

// מוריד את רשימת ספקי האינטרנט החינמית של DB-IP (מתעדכנת פעם בחודש, רישיון CC BY 4.0
// שמחייב קישור אליהם בכל מסך שמציג את התוצאה). כשל בהורדה לא פוגע בכלום חוץ משם הספק
public class InternetProviderListWorker(
    InternetProviderDirectory directory,
    IHttpClientFactory httpClientFactory,
    ILogger<InternetProviderListWorker> logger) : BackgroundService
{
    private const int MaxListBytes = 64 * 1024 * 1024;
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromHours(1);

    private string? _loadedMonth;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var succeeded = await RefreshAsync(DateTime.UtcNow, stoppingToken);
            await Task.Delay(succeeded ? CheckInterval : RetryInterval, stoppingToken);
        }
    }

    public async Task<bool> RefreshAsync(DateTime now, CancellationToken ct)
    {
        // בתחילת חודש הקובץ החדש עוד לא תמיד פורסם, ואז משתמשים בקודם
        foreach (var month in new[] { now.ToString("yyyy-MM"), now.AddMonths(-1).ToString("yyyy-MM") })
        {
            if (month == _loadedMonth) return true;
            try
            {
                if (!await TryLoadAsync(month, ct)) continue;
                _loadedMonth = month;
                logger.LogInformation("רשימת ספקי האינטרנט נטענה: {Month}", month);
                return true;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "טעינת רשימת ספקי האינטרנט {Month} נכשלה", month);
                directory.ReportLoadFailure(ex is HttpRequestException { StatusCode: { } status } ? $"HTTP {(int)status}" : ex.GetType().Name);
            }
        }

        return false;
    }

    private async Task<bool> TryLoadAsync(string month, CancellationToken ct)
    {
        using var client = httpClientFactory.CreateClient();
        // אתרים רבים חוסמים בקשות בלי זיהוי, וזו ברירת המחדל של HttpClient
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ProviderListUpdater/1.0");
        using var response = await client.GetAsync(
            $"https://download.db-ip.com/free/dbip-asn-lite-{month}.mmdb.gz", HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            logger.LogWarning("רשימת ספקי האינטרנט {Month} לא נמצאה באתר DB-IP", month);
            directory.ReportLoadFailure("HTTP 404");
            return false;
        }
        response.EnsureSuccessStatusCode();

        await using var gzip = new GZipStream(await response.Content.ReadAsStreamAsync(ct), CompressionMode.Decompress);
        using var list = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await gzip.ReadAsync(buffer, ct)) > 0)
        {
            if (list.Length + read > MaxListBytes) throw new InvalidDataException("רשימת הספקים גדולה מהצפוי");
            list.Write(buffer, 0, read);
        }

        list.Position = 0;
        directory.Load(list);
        return true;
    }
}
