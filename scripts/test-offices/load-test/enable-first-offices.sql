-- מפעיל את המנהל ואת 5 העובדים של 10 משרדי הבדיקה הראשונים, לזמן בדיקת זמן האמת.
-- PasswordHashHex מגיע מ-password.mjs. לכיבוי: disable-test-users.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
BEGIN TRANSACTION;

DECLARE @HashBytes varbinary(61) = CONVERT(varbinary(61), '$(PasswordHashHex)', 2);
DECLARE @PasswordHash nvarchar(max) = CAST(N'' AS xml).value('xs:base64Binary(sql:variable("@HashBytes"))', 'nvarchar(max)');

UPDATE dbo.Users
SET PasswordHash = @PasswordHash, IsActive = 1, FailedLoginAttempts = 0, LockedOutUntil = NULL, UpdatedAt = SYSUTCDATETIME()
WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]' AND TenantId <= N'test-office-010' AND CreatedBy = N'test-offices-script';

IF @@ROWCOUNT <> 60
    THROW 50001, N'Expected 60 test users. Run create first. Nothing was changed.', 1;

COMMIT;
