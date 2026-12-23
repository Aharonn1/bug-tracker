using System.ComponentModel.DataAnnotations;

namespace MyBackendApi.Models.DTOs.Auth;

// אורך מינימלי של 12 ולא כללי מורכבות, בהתאם ל-NIST SP 800-63B: אורך הוא גורם
// החוזק המשמעותי ביותר, וכללי מורכבות דוחפים לדפוסים צפויים ("Password1!")
public record ResetPasswordRequestDto(
    [Required] string Token,
    [Required][MinLength(12)] string NewPassword
);
