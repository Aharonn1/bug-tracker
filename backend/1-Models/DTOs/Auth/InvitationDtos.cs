using System.ComponentModel.DataAnnotations;

namespace MyBackendApi.Models.DTOs.Auth;

public record CreateInvitationRequestDto(
    [Required][EmailAddress][MaxLength(256)] string Email
);

// אותה מדיניות אורך סיסמה כמו ResetPasswordRequestDto (NIST SP 800-63B)
public record AcceptInvitationRequestDto(
    [Required] string Token,
    [Required][MaxLength(120)] string FullName,
    [Required][MinLength(12)] string Password
);

public record InvitationResponseDto(
    long Id,
    string Email,
    DateTime CreatedAt,
    DateTime ExpiresAt
);
