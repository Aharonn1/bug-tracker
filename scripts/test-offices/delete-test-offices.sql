-- מוחק את משרדי הבדיקה test-office-001 עד test-office-100 ואת כל מה שנרשם תחתם.
-- לא נוגע באף משרד אחר. אי אפשר לבטל את המחיקה.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
BEGIN TRANSACTION;

DELETE FROM dbo.SystemErrorIncidents WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]';
DELETE FROM dbo.BugReports WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]';
DELETE FROM dbo.McpToolCallLogs WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]';
DELETE FROM dbo.FailedIncidentIngestions WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]';
DELETE FROM dbo.LoginAttempts WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]';
-- הטבלה קיימת רק אחרי שממזגים את PR 42
IF OBJECT_ID(N'dbo.Invitations') IS NOT NULL
    EXEC(N'DELETE FROM dbo.Invitations WHERE TenantId LIKE N''test-office-[0-9][0-9][0-9]''');
DELETE FROM dbo.Users WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]';

COMMIT;

SELECT COUNT(*) AS TestUsersLeft FROM dbo.Users WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]';
