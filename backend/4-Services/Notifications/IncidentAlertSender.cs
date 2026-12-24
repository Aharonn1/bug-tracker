using SendGrid;
using SendGrid.Helpers.Mail;

namespace MyBackendApi.Services.Notifications;

public record AlertRecipient(string Email, string FullName);

public interface IIncidentAlertSender
{
    // חריגה = המייל לא נשלח ויש לנסות שוב
    Task SendAsync(IReadOnlyList<AlertRecipient> recipients, IncidentAlertEmail email, CancellationToken ct);
}

public class SendGridIncidentAlertSender(
    IConfiguration configuration,
    ILogger<SendGridIncidentAlertSender> logger) : IIncidentAlertSender
{
    public async Task SendAsync(IReadOnlyList<AlertRecipient> recipients, IncidentAlertEmail email, CancellationToken ct)
    {
        var apiKey = configuration["SendGrid:ApiKey"];
        var fromEmail = configuration["SendGrid:FromEmail"];

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(fromEmail))
        {
            logger.LogWarning("SendGrid לא מוגדר (SendGrid:ApiKey/FromEmail) - מדלג על המייל {Subject}", email.Subject);
            return;
        }

        var from = new EmailAddress(fromEmail, "BugReports - התראות תקריות");
        var tos = recipients.Select(r => new EmailAddress(r.Email, r.FullName)).ToList();
        var message = MailHelper.CreateSingleEmailToMultipleRecipients(from, tos, email.Subject, email.Body, null);

        var response = await new SendGridClient(apiKey).SendEmailAsync(message, ct);
        if ((int)response.StatusCode >= 400)
        {
            throw new HttpRequestException(
                $"SendGrid החזיר {(int)response.StatusCode}: {await response.Body.ReadAsStringAsync(ct)}");
        }
    }
}
