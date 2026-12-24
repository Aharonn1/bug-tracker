using MyBackendApi.Models.DTOs.Auth;

namespace MyBackendApi.Services.Interfaces;

public interface IInvitationService
{
    Task<InvitationResponseDto> InviteAsync(int invitedByUserId, string email, CancellationToken ct = default);
    Task<IReadOnlyList<InvitationResponseDto>> GetPendingAsync(CancellationToken ct = default);
    Task CancelAsync(long id, CancellationToken ct = default);
    Task AcceptAsync(AcceptInvitationRequestDto dto, CancellationToken ct = default);
}

public interface IInvitationEmailSender
{
    Task<bool> SendAsync(string toEmail, string invitedByName, string rawToken, DateTime expiresAt, CancellationToken ct = default);
}
