using System.Net;
using System.Net.Sockets;
using MaxMind.Db;

namespace MyBackendApi.Services.Core;

// איזה ספק אינטרנט מחזיק בכתובת. הרשימה יושבת בזיכרון השרת, כך שכתובות של לקוחות לא
// נשלחות לשום גורם חיצוני. ריקה עד ש-InternetProviderListWorker טוען אותה
public sealed class InternetProviderDirectory
{
    // הרשימה מכילה שמות רשמיים באנגלית. לספקים המוכרים בארץ מציגים את השם שהלקוח מכיר
    private static readonly Dictionary<long, string> HebrewNames = new()
    {
        [8551] = "בזק בינלאומי",
        [8203] = "בזק בינלאומי",
        [6810] = "בזק",
        [12400] = "פרטנר",
        [5486] = "פרטנר",
        [1680] = "סלקום",
        [12849] = "הוט",
        [16116] = "פלאפון",
        [198484] = "גולן טלקום",
        [47956] = "אקספון 018",
        [42925] = "אינטרנט רימון",
        [50463] = "טריפל סי",
        [21145] = "IBC (סיבים)",
    };

    private volatile Reader? _reader;
    private volatile string? _loadError = "טרם הורדה";

    // למה אין רשימה בזיכרון. null = יש. בלי זה "הכתובת לא מוכרת" ו"ההורדה נכשלה" נראים אותו דבר במסך
    public string? LoadError => _reader is null ? _loadError : null;

    public void ReportLoadFailure(string reason) => _loadError = reason;

    // זורק InvalidDatabaseException על קובץ פגום, ואז הרשימה הקודמת נשארת בשימוש.
    // הקודמת לא נסגרת ידנית: ייתכן שבקשה אחרת קוראת ממנה כרגע
    public void Load(Stream mmdb) => _reader = new Reader(mmdb);

    public string? Find(string? ipAddress)
    {
        if (_reader is not { } reader || !IPAddress.TryParse(ipAddress, out var ip)) return null;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6 && reader.Metadata.IPVersion == 4) return null;

        var record = reader.Find<Dictionary<string, object>>(ip);
        if (record is null) return null;

        if (record.TryGetValue("autonomous_system_number", out var number)
            && HebrewNames.TryGetValue(Convert.ToInt64(number), out var hebrewName))
        {
            return hebrewName;
        }

        return record.TryGetValue("autonomous_system_organization", out var name) ? name as string : null;
    }
}
