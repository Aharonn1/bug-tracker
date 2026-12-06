using MyBackendApi.Data;
using MyBackendApi.Models.Entities;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Tenancy;

namespace MyBackendApi.Services.Mcp;

// נקודת-אמת יחידה לכתיבת שורת ביקורת אחת לכל קריאת כלי MCP - כל שלושת
// הכלים ב-IncidentMcpTools קוראים לכאן (דרך ExecuteToolAsync שם) במקום
// לשכפל את קריאת ה-Logging שלוש פעמים inline. בכוונה לא בולע/לא זורק:
// כישלון בכתיבת שורת-ביקורת לעולם לא אמור להפיל את קריאת הכלי עצמה (אותה
// פילוסופיה בדיוק כמו notificationService/pushNotifier ב-IncidentService) -
// אבל גם לא רוצים "לאבד" שורות ביקורת בשקט בלי שום סימן, אז זה מתועד ב-ILogger
public class McpAuditLogger(AppDbContext context, ICurrentTenantProvider tenantProvider, ICurrentUserProvider currentUserProvider, ILogger<McpAuditLogger> logger)
{
    public async Task LogAsync(string toolName, bool success, CancellationToken ct = default)
    {
        try
        {
            context.McpToolCallLogs.Add(new McpToolCallLog
            {
                TenantId = tenantProvider.TenantId,
                UserId = currentUserProvider.UserId,
                ToolName = toolName,
                CalledAt = DateTime.UtcNow,
                Success = success,
            });

            await context.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "כשל בכתיבת שורת ביקורת עבור קריאת כלי MCP {ToolName} - הקריאה עצמה לא נפגעה מזה", toolName);
        }
    }
}
