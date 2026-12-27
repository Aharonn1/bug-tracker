-- מחזיר את מנהלי משרדי הבדיקה למצב שאי אפשר להתחבר בו, וסופר מכמה כתובות הם התחברו.
-- הכתובת נרשמת בשרת ולא נשלחת על ידי המחשב. הכתובות עצמן לא מודפסות
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

DECLARE @HashBytes varbinary(61) = 0x0100000002000186A000000010 + CRYPT_GEN_RANDOM(48);
DECLARE @PasswordHash nvarchar(max) = CAST(N'' AS xml).value('xs:base64Binary(sql:variable("@HashBytes"))', 'nvarchar(max)');
DECLARE @Managers TABLE (TenantId nvarchar(450), EnabledAt datetime2);

UPDATE dbo.Users
SET PasswordHash = @PasswordHash, IsActive = 0, UpdatedAt = SYSUTCDATETIME()
OUTPUT inserted.TenantId, deleted.UpdatedAt INTO @Managers
WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]' AND CreatedBy = N'test-offices-script' AND IsActive = 1;

SELECT COUNT(DISTINCT a.TenantId) AS OfficesSignedIn, COUNT(DISTINCT a.IpAddress) AS DifferentAddresses
FROM dbo.LoginAttempts a
JOIN @Managers m ON m.TenantId = a.TenantId AND a.AttemptedAt >= m.EnabledAt
WHERE a.Outcome = 0; -- Success

SELECT COUNT(*) AS TestUsersStillActive
FROM dbo.Users WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]' AND IsActive = 1;
