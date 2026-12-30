using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MyBackendApi.Models.Common;

namespace MyBackendApi.Services.Realtime;

// Hub מאומת (JWT) - מצטרף אוטומטית ל"קבוצה" לפי ה-tenantId מהטוקן (אותו claim
// בדיוק כמו HttpContextTenantProvider), כך שדחיפות (ראו IncidentPushNotifier)
// מגיעות רק ללקוחות של אותו לקוח בדיוק - אותו עיקרון בידוד כמו ה-Global Query
// Filter ב-AppDbContext, רק בערוץ push ולא בשאילתת DB. SiteAdmin רואה את כל
// המשרדים, ולכן הוא בקבוצה משלו שמקבלת עדכון על כולם. חד-כיווני (שרת->לקוח
// בלבד) - אין כאן שום מתודה שהלקוח קורא לשרת
[Authorize]
public class IncidentHub : Hub
{
    // נקודתיים, כדי שלא יתנגש עם מזהה של משרד
    public const string SiteAdminsGroup = "role:site-admin";

    private const string TenantClaimType = "tenantId";

    public override async Task OnConnectedAsync()
    {
        var tenantId = Context.User?.FindFirst(TenantClaimType)?.Value;
        if (Context.User?.IsInRole(nameof(UserRole.SiteAdmin)) == true)
        {
            // לא גם לקבוצת המשרד שלו, אחרת כל תקלה שם הייתה נדחפת אליו פעמיים
            await Groups.AddToGroupAsync(Context.ConnectionId, SiteAdminsGroup);
        }
        else if (!string.IsNullOrWhiteSpace(tenantId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, tenantId);
        }

        await base.OnConnectedAsync();
    }
}
