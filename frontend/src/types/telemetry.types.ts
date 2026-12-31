export interface ClientTelemetryProbeDto {
  tenantId: string;
  stationId?: string | null;
  latencyMs: number;
  effectiveConnectionType?: string | null;
  downlinkSpeedMbps?: number | null;
  executionLagMs: number;
  frameJankMs?: number | null;
  hardwareConcurrency?: number | null;
  deviceMemoryGb?: number | null;
  pingAttempts: number;
  pingFailures: number;
  userAgent: string;
  currentUrl: string;
  // לפיהם השרת יודע אם איטי רק אצלנו או בכל האינטרנט של הלקוח
  externalLatencyMs: number | null;
  externalPingFailures: number;
}

// תוצאת בדיקת הרשת ה"כללית" מול שרת חיצוני (לא שלנו)
export interface ExternalConnectivityResult {
  latencyMs: number | null;
  pingAttempts: number;
  pingFailures: number;
}

// הספק והכתובת של מי ששואל. ipAddress חסר עד שהשרת החדש עולה
export interface InternetProviderDto {
  provider: string | null;
  ipAddress?: string;
  // למה רשימת הספקים לא נטענה בשרת. null = נטענה, והכתובת פשוט לא מוכרת
  listError?: string | null;
}

// עובדים אחרים מאותו משרד ומאותו ספק, שנבדקו בשעה האחרונה
export interface OfficeInternetNowDto {
  colleaguesChecked: number;
  colleaguesWithProblem: number;
}

// הבדיקות של משרד אחד ב-30 הימים האחרונים. hour הוא תחילת שעה אחת ביום אחד, ב-UTC
export interface OfficeInternetHistoryDto {
  usersChecked: number;
  usersWithProblem: number;
  averageLatencyMs: number | null;
  averageDownloadMbps: number | null;
  averageUploadMbps: number | null;
  hours: { hour: string; checks: number; clientProblems: number; serverProblems: number }[];
  reports: InternetReportDto[];
}

// הדוח המלא של המסך "האינטרנט שלי", כפי שנשמר בשרת
export interface SaveInternetReportDto {
  verdict: string;
  automatic: boolean;
  latencyMs: number | null;
  externalLatencyMs: number | null;
  pingAttempts: number;
  pingFailures: number;
  downloadMbps: number | null;
  uploadMbps: number | null;
  gatewayStatus: string | null;
}

export interface InternetReportDto extends SaveInternetReportDto {
  id: number;
  checkedAt: string;
  userName: string | null;
  provider: string | null;
}

// תוצאת בדיקת שער ממשלתי - תואם ל-GatewayDiagnosticResult בבקאנד
// (DiagnosticPlugins.cs). Status הוא "Healthy" / "Degraded" / "Down" / "Unknown"
export interface GatewayDiagnosticResult {
  status: string;
  latencyMs: number;
  httpCode: number;
  packetLoss: string;
}

export type TelemetryStatusColor = 'Red' | 'Yellow' | 'Green';

export interface TelemetryDiagnosticReport {
  statusColor: TelemetryStatusColor;
  summaryTitle: string;
  actionableRecommendation: string;
  isIssueLocalToClient: boolean;
  isFixableByRestart: boolean;
}

export interface OpsSummaryDto {
  totalRequests: number;
  failedRequests: number;
  medianResponseTimeMs: number;
  generatedAt: string;
}

export interface MetricPointDto {
  timestamp: string;
  value: number | null;
}

// "האם Azure עצמו מסמן את המשאב הזה בדיוק כ-Unavailable/Degraded" - לא
// נגזר מהמדדים שמסביב, שאלה נפרדת לגמרי (ראו AzureResourceHealthReader)
export interface ResourceHealthStatusDto {
  availabilityState: string;
  title: string | null;
  summary: string | null;
  reportedTime: string | null;
}

// ספירות אירועים נקודתיים (לא אחוזי ניצול לאורך זמן) - מגיע מ-Diagnostic
// Settings שמוזרמים ל-Log Analytics, לא ממדדי Azure Monitor הרגילים
export interface SqlDiagnosticSummaryDto {
  errorsCount: number;
  blocksCount: number;
  deadlocksCount: number;
  timeoutsCount: number;
  generatedAt: string;
  // null למי שאינו מנהל-על, או כשאין שגיאות
  errors: SqlErrorDto[] | null;
}

export interface SqlErrorDto {
  number: number | null;
  message: string | null;
  count: number;
  lastSeen: string | null;
}

export interface SqlHealthMetricsDto {
  dtuPercent: MetricPointDto[];
  workersPercent: MetricPointDto[];
  sessionsPercent: MetricPointDto[];
  generatedAt: string;
  resourceHealth: ResourceHealthStatusDto | null;
  diagnosticSummary: SqlDiagnosticSummaryDto | null;
  dtuLimit: number | null;
}

export interface AppServiceHealthMetricsDto {
  cpuTimeSeconds: MetricPointDto[];
  memoryWorkingSetBytes: MetricPointDto[];
  requests: MetricPointDto[];
  http5xx: MetricPointDto[];
  averageResponseTimeSeconds: MetricPointDto[];
  httpQueueLength: MetricPointDto[];
  generatedAt: string;
  resourceHealth: ResourceHealthStatusDto | null;
  // אחוזים ברמת ה-App Service Plan - אותם מדדים בדיוק ש-backend-cpu-high-alert
  // ו-backend-memory-high-alert מתריעים עליהם, לראות את המגמה לפני שהיא חוצה סף
  cpuPercent: MetricPointDto[] | null;
  memoryPercent: MetricPointDto[] | null;
}

// תקלה שמיקרוסופט עצמה מכריזה עליה (Service Issue / Planned Maintenance /
// Health Advisory) ברמת ה-subscription/אזור - לא נגזר ממדדים שלנו, שונה
// מהותית מ-AppServiceHealthMetricsDto/SqlHealthMetricsDto
export interface ServiceHealthEventDto {
  eventType: string;
  status: string;
  title: string;
  summary: string | null;
  lastUpdateTime: string | null;
  impactedServices: string[];
}

export interface AzureServiceHealthDto {
  activeEvents: ServiceHealthEventDto[];
  generatedAt: string;
}

export interface DailyOccurrenceCountDto {
  day: number;
  count: number;
}

export interface AlertTypeCountDto {
  alertType: string;
  count: number;
}

// נספר מתוך לוג הוספה-בלבד (AzureAlertOccurrences בבקאנד), לא מתקריות
// מדודפלקות - ראו הסבר בבקאנד. earliestTrackedOccurrence הוא null אם
// עדיין לא נרשמה אף התרעה אי-פעם; כל תאריך לפני הערך הזה הוא "עוד לא
// עקבנו באותה תקופה", לא "לא קרה כלום"
export interface AzureHealthMonthlySummaryDto {
  year: number;
  month: number;
  totalOccurrences: number;
  dailyBreakdown: DailyOccurrenceCountDto[];
  byAlertType: AlertTypeCountDto[];
  earliestTrackedOccurrence: string | null;
}

// metrics הם null כש-Azure עצמו כבר לא שומר נתונים לטווח הזה (93 יום
// למדדים, 30 יום ל-Log Analytics) - לא תקלה, מגבלת פלטפורמה
export interface AzureHealthMonthlyDto {
  occurrences: AzureHealthMonthlySummaryDto;
  appServiceMetrics: AppServiceHealthMetricsDto | null;
  sqlMetrics: SqlHealthMetricsDto | null;
}

// "הסבר את החודש" - פסקת AI שנוצרת פעם אחת מתוך AzureHealthMonthlyDto
// ונשמרת לצמיתות ב-DB (אותו עיקרון כמו autoRcaReport על תקרית)
export interface AzureHealthNarrativeDto {
  narrative: string;
  generatedAt: string;
}
