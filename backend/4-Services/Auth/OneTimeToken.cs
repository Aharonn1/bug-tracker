using System.Security.Cryptography;
using System.Text;

namespace MyBackendApi.Services.Auth;

// טוקן חד-פעמי שנשלח במייל (איפוס סיסמה, הזמנה). ב-DB נשמר רק ה-hash
public static class OneTimeToken
{
    public static string Generate() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static string Hash(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
}
