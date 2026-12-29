-- מוחק את כל התקלות של 100 משרדי הבדיקה, גם כאלה שהאתר דיווח עליהן לבד בבדיקת הבאג האמיתי
-- ואין בהן סימון. המשרדים והעובדים נשארים.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
BEGIN TRANSACTION;

DELETE FROM dbo.PendingIncidentReports WHERE DtoJson LIKE N'%"TenantId":"test-office-[0-9][0-9][0-9]"%';
DELETE FROM dbo.FailedIncidentIngestions WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]';
DELETE FROM dbo.SystemErrorIncidents WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]';

COMMIT;

SELECT COUNT(*) AS TestFaultsLeft FROM dbo.SystemErrorIncidents WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]';
