-- 100 משרדי הבדיקה מדווחים בבת אחת, כל משרד על תקלה אחת עד שלוש (200 דיווחים).
-- הדיווחים נכנסים לתור PendingIncidentReports, אותו תור שאליו ה-API שומר כל
-- דיווח, והשרת מעבד אותם כרגיל. כל תקלה רשומה על עובד אחר של המשרד.
-- הקודים לא מפעילים את סוכן ה-AI (הוא רץ אוטומטית רק על AZURE_PLATFORM_ISSUE).
--
-- הרצה חוזרת מעלה את מונה ההופעות ולא יוצרת תקלות חדשות.
-- למחיקה: delete-reports-test-offices.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
BEGIN TRANSACTION;

DECLARE @Faults TABLE (Slot int, ErrorCode nvarchar(100), ErrorMessage nvarchar(400), StackTrace nvarchar(400));
INSERT INTO @Faults VALUES
    (1, N'CLIENT_HANDLED_API_FAILURE', N'[בדיקה] טעינת רשימת התיקים נכשלה', NULL),
    (2, N'CLIENT_UNHANDLED_ERROR', N'[בדיקה] TypeError: Cannot read properties of undefined (reading ''caseNumber'')', N'at CaseDetails (test-office-simulation)'),
    (3, N'CLIENT_NETWORK_DEGRADED', N'[בדיקה] זמן תגובה גבוה ברשת המשרד', NULL);

INSERT INTO dbo.PendingIncidentReports (DtoJson, EnqueuedAt)
SELECT (SELECT u.TenantId AS TenantId, f.ErrorCode AS ErrorCode, f.ErrorMessage AS ErrorMessage, f.StackTrace AS StackTrace,
               N'test-office-simulation' AS ExternalReferenceId, u.Id AS ReportedByUserId,
               CONVERT(nvarchar(33), SYSUTCDATETIME(), 126) + N'Z' AS ReceivedAt
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER), SYSUTCDATETIME()
FROM (SELECT Id, TenantId, CAST(RIGHT(TenantId, 3) AS int) AS OfficeNumber,
             ROW_NUMBER() OVER (PARTITION BY TenantId ORDER BY Id) AS Slot
      FROM dbo.Users WHERE Role = 1 AND TenantId LIKE N'test-office-[0-9][0-9][0-9]') u
JOIN @Faults f ON f.Slot = u.Slot
WHERE f.Slot <= 1 + u.OfficeNumber % 3;

IF @@ROWCOUNT <> 200
    THROW 50001, N'Expected 200 reports. Nothing was saved.', 1;

COMMIT;

-- עד 3 דקות המתנה לעיבוד, כדי שהתוצאה תופיע ביומן ההרצה
DECLARE @Started datetime2 = SYSUTCDATETIME();
WHILE DATEDIFF(second, @Started, SYSUTCDATETIME()) < 180
  AND EXISTS (SELECT 1 FROM dbo.PendingIncidentReports WHERE DtoJson LIKE N'%test-office-simulation%')
    WAITFOR DELAY '00:00:02';

SELECT DATEDIFF(second, @Started, SYSUTCDATETIME()) AS Seconds,
       (SELECT COUNT(*) FROM dbo.PendingIncidentReports WHERE DtoJson LIKE N'%test-office-simulation%') AS StillQueued,
       (SELECT COUNT(*) FROM dbo.FailedIncidentIngestions WHERE ResolvedAt IS NULL AND TenantId LIKE N'test-office-[0-9][0-9][0-9]') AS Failed,
       COUNT(*) AS Faults, COUNT(DISTINCT TenantId) AS Offices
FROM dbo.SystemErrorIncidents WHERE ExternalReferenceId = N'test-office-simulation';
