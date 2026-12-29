-- מוחק קריסות עמוד קודמות של 10 משרדי הבדיקה הראשונים, כדי שהקריסה בבדיקה תהיה תקלה חדשה
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

DELETE FROM dbo.SystemErrorIncidents
WHERE TenantId LIKE N'test-office-[0-9][0-9][0-9]' AND TenantId <= N'test-office-010' AND ErrorCode = N'CLIENT_JS_CRASH';
