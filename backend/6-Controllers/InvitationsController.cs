using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MyBackendApi.Models.DTOs.Auth;
using MyBackendApi.Services.Auth;
using MyBackendApi.Services.Interfaces;

namespace MyBackendApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class InvitationsController(
    IInvitationService invitationService,
    ICurrentUserProvider currentUserProvider) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting("invite")]
    [ProducesResponseType(typeof(InvitationResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Invite([FromBody] CreateInvitationRequestDto dto, CancellationToken ct)
    {
        if (!currentUserProvider.IsAdminOrAbove) return ManagersOnly();

        var invitation = await invitationService.InviteAsync(currentUserProvider.UserId!.Value, dto.Email, ct);
        return StatusCode(StatusCodes.Status201Created, invitation);
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<InvitationResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPending(CancellationToken ct) =>
        currentUserProvider.IsAdminOrAbove ? Ok(await invitationService.GetPendingAsync(ct)) : ManagersOnly();

    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Cancel([FromRoute] long id, CancellationToken ct)
    {
        if (!currentUserProvider.IsAdminOrAbove) return ManagersOnly();

        await invitationService.CancelAsync(id, ct);
        return NoContent();
    }

    [HttpPost("accept")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Accept([FromBody] AcceptInvitationRequestDto dto, CancellationToken ct)
    {
        await invitationService.AcceptAsync(dto, ct);
        return NoContent();
    }

    private ObjectResult ManagersOnly() =>
        StatusCode(StatusCodes.Status403Forbidden, new { message = "רק מנהל/ת משרד יכול/ה להזמין עובדים" });
}
