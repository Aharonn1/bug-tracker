-- מוחק רק את התקלות שנוצרו ב-report-test-offices.sql. המשרדים והעובדים נשארים.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
BEGIN TRANSACTION;

DELETE FROM dbo.PendingIncidentReports WHERE DtoJson LIKE N'%test-office-simulation%';
DELETE FROM dbo.FailedIncidentIngestions WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]' AND DtoJson LIKE N'%test-office-simulation%';
DELETE FROM dbo.SystemErrorIncidents WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]' AND ExternalReferenceId = N'test-office-simulation';

COMMIT;

SELECT COUNT(*) AS TestFaultsLeft FROM dbo.SystemErrorIncidents WHERE ExternalReferenceId = N'test-office-simulation';
