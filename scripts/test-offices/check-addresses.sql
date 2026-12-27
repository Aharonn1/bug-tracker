-- ממתין לדיווחים של הרצה אחת (send-report.sh) וסופר מכמה כתובות IP הם הגיעו.
-- הכתובת נרשמת בשרת ולא נשלחת על ידי המדווח. RunId מגיע מ-sqlcmd -v
SET NOCOUNT ON;

DECLARE @Reports TABLE (Office nvarchar(64), ClientIp nvarchar(64), At datetime2);
DECLARE @Started datetime2 = SYSUTCDATETIME();

-- עד 30 דקות: GitHub מריץ רק כ-20 מחשבים בו-זמנית
WHILE 1 = 1
BEGIN
    DELETE FROM @Reports;
    INSERT INTO @Reports
    SELECT i.TenantId, JSON_VALUE(d.RawPayload, '$.clientIp'), i.CreatedAt
    FROM dbo.SystemErrorIncidents i
    JOIN dbo.IncidentDetailPayloads d ON d.IncidentId = i.IncidentId
    WHERE i.ExternalReferenceId = N'test-office-simulation' AND i.CaseNumber = N'$(RunId)'
      AND i.TenantId LIKE N'test-office-[0-9][0-9][0-9]';

    IF (SELECT COUNT(*) FROM @Reports) >= 100 OR DATEDIFF(minute, @Started, SYSUTCDATETIME()) >= 30 BREAK;
    WAITFOR DELAY '00:00:05';
END;

SELECT COUNT(DISTINCT Office) AS Offices, COUNT(DISTINCT ClientIp) AS DifferentAddresses,
       DATEDIFF(second, MIN(At), MAX(At)) AS SecondsFirstToLast
FROM @Reports;

SELECT LEFT(ClientIp, 45) AS SharedAddress, COUNT(*) AS Offices
FROM @Reports GROUP BY ClientIp HAVING COUNT(*) > 1 ORDER BY COUNT(*) DESC;

IF (SELECT COUNT(DISTINCT Office) FROM @Reports) < 100
    THROW 50001, N'Not all 100 offices were saved.', 1;
