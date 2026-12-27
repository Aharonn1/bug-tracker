-- מפעיל את 100 מנהלי משרדי הבדיקה לזמן בדיקת העומס. PasswordHashHex מגיע מ-password.mjs
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
BEGIN TRANSACTION;

DECLARE @HashBytes varbinary(61) = CONVERT(varbinary(61), '$(PasswordHashHex)', 2);
DECLARE @PasswordHash nvarchar(max) = CAST(N'' AS xml).value('xs:base64Binary(sql:variable("@HashBytes"))', 'nvarchar(max)');

UPDATE dbo.Users
SET PasswordHash = @PasswordHash, IsActive = 1, FailedLoginAttempts = 0, LockedOutUntil = NULL, UpdatedAt = SYSUTCDATETIME()
WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]' AND Role = 2 AND CreatedBy = N'test-offices-script';

IF @@ROWCOUNT <> 100
    THROW 50001, N'Expected 100 test managers. Run create first. Nothing was changed.', 1;

COMMIT;
