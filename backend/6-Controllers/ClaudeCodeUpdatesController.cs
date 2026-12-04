using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MyBackendApi.Services.Agent;
using MyBackendApi.Services.Auth;

namespace MyBackendApi.Controllers;

// עדכוני Claude Code (כלי-הפיתוח) - עמוד-מידע ל-SiteAdmin בלבד, באותה רוח
// כמו שאר הרכיבים מבוססי-AI בפרויקט: GET קורא רק מה-DB (חינמי, אין צורך
// ב-rate-limit), POST מפעיל קריאת-רשת חיצונית ולעיתים גם AI אמיתי -
// ai-investigate policy, אותה סיבה בדיוק כמו diagnose-agent/azure-health-narrative
[ApiController]
[Route("api/[controller]")]
public class ClaudeCodeUpdatesController(
    ClaudeCodeUpdateCheckerService checkerService,
    ICurrentUserProvider currentUserProvider) : ControllerBase
{
    [HttpGet("latest")]
    public async Task<IActionResult> GetLatest(CancellationToken ct)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול לצפות בעדכוני Claude Code" });
        }

        var latest = await checkerService.GetLatestAsync(ct);
        return latest is null ? NoContent() : Ok(latest);
    }

    [HttpGet("all")]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול לצפות בעדכוני Claude Code" });
        }

        var all = await checkerService.GetAllAsync(ct);
        return Ok(all);
    }

    [HttpPost("check-now")]
    [EnableRateLimiting("ai-investigate")]
    public async Task<IActionResult> CheckNow(CancellationToken ct)
    {
        if (!currentUserProvider.IsSiteAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל-על יכול להפעיל בדיקה ידנית" });
        }

        var result = await checkerService.CheckForUpdatesAsync(ct);
        return result is null
            ? StatusCode(StatusCodes.Status502BadGateway, new { message = "לא ניתן היה לשלוף או לפרש את דף העדכונים כרגע" })
            : Ok(result);
    }
}
