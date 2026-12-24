using MyBackendApi.Services.Interfaces;
using SendGrid;
using SendGrid.Helpers.Mail;

namespace MyBackendApi.Services.Auth;

public class InvitationEmailSender(IConfiguration configuration, ILogger<InvitationEmailSender> logger) : IInvitationEmailSender
{
    public async Task<bool> SendAsync(string toEmail, string invitedByName, string rawToken, DateTime expiresAt, CancellationToken ct = default)
    {
        var apiKey = configuration["SendGrid:ApiKey"];
        var fromEmail = configuration["SendGrid:FromEmail"];
        var frontendBaseUrl = configuration["Frontend:BaseUrl"];

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(fromEmail) || string.IsNullOrWhiteSpace(frontendBaseUrl))
        {
            logger.LogError("SendGrid:ApiKey/FromEmail או Frontend:BaseUrl לא מוגדרים - אי אפשר לשלוח הזמנה");
            return false;
        }

        var link = $"{frontendBaseUrl.TrimEnd('/')}/?inviteToken={Uri.EscapeDataString(rawToken)}";
        var body =
            $"""
            שלום,

            {invitedByName} הזמין/ה אותך להצטרף למשרד במערכת BugReports.

            לחץ על הקישור הבא כדי לבחור סיסמה (בתוקף עד {expiresAt:dd/MM/yyyy}):
            {link}

            אם לא ציפית להזמנה הזו, אפשר להתעלם מההודעה.
            """;

        try
        {
            var msg = MailHelper.CreateSingleEmail(
                new EmailAddress(fromEmail, "BugReports"), new EmailAddress(toEmail), "הזמנה להצטרף ל-BugReports", body, null);
            var response = await new SendGridClient(apiKey).SendEmailAsync(msg, ct);
            if ((int)response.StatusCode < 400) return true;

            logger.LogError("SendGrid החזיר שגיאה ({StatusCode}) בשליחת הזמנה: {Body}",
                response.StatusCode, await response.Body.ReadAsStringAsync(ct));
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "כשל בשליחת מייל הזמנה");
            return false;
        }
    }
}
