import type { AppServiceHealthMetricsDto, AzureHealthMonthlyDto, AzureHealthNarrativeDto, AzureServiceHealthDto, ClientTelemetryProbeDto, GatewayDiagnosticResult, InternetProviderDto, OfficeInternetHistoryDto, OfficeInternetNowDto, OpsSummaryDto, SaveInternetReportDto, SqlHealthMetricsDto, TelemetryDiagnosticReport } from '../types/telemetry.types';
import { AI_TIMEOUT_MS, openStream, request } from './apiClient';

export const telemetryService = {
  probe(dto: ClientTelemetryProbeDto): Promise<TelemetryDiagnosticReport> {
    return request('Telemetry/probe', 'כשל בבדיקת איכות החיבור', { method: 'POST', body: dto });
  },

  getMyInternetProvider(): Promise<InternetProviderDto> {
    return request('Telemetry/my-internet-provider', 'כשל בזיהוי ספק האינטרנט');
  },

  // true = המחשב הזה נבחר להריץ עכשיו את הבדיקה האוטומטית של המשרד
  claimInternetReport(): Promise<boolean> {
    return request('Telemetry/claim-internet-report', 'כשל בתזמון בדיקת האינטרנט', { method: 'POST' });
  },

  saveInternetReport(report: SaveInternetReportDto): Promise<void> {
    return request('Telemetry/internet-report', 'שמירת דוח האינטרנט נכשלה', { method: 'POST', body: report, emptyOn: [204] });
  },

  getMyOfficeInternet(): Promise<OfficeInternetNowDto> {
    return request('Telemetry/my-office-internet', 'כשל בהשוואה לשאר המשרד');
  },

  getOfficeInternetHistory(tenantId: string): Promise<OfficeInternetHistoryDto> {
    return request(`Telemetry/office-internet-history?tenantId=${encodeURIComponent(tenantId)}`, 'כשל בטעינת היסטוריית האינטרנט');
  },

  downloadTest(kb: number, signal: AbortSignal): Promise<Response> {
    return openStream(`Telemetry/download-test?kb=${kb}`, 'בדיקת מהירות ההורדה נכשלה', signal);
  },

  // השרת זורק את התוכן - רק כדי למדוד כמה זמן לוקח לשלוח אותו
  uploadTest(content: string, timeoutMs: number): Promise<void> {
    return request('Telemetry/upload-test', 'בדיקת מהירות ההעלאה נכשלה', { method: 'POST', body: { content }, timeoutMs, emptyOn: [204] });
  },

  getOpsSummary(minutes: number): Promise<OpsSummaryDto | null> {
    return request(`Telemetry/ops-summary?minutes=${minutes}`, 'כשל בטעינת נתוני ניטור', { emptyOn: [204] });
  },

  getSqlHealthMetrics(hours: number): Promise<SqlHealthMetricsDto | null> {
    return request(`Telemetry/sql-health-metrics?hours=${hours}`, 'כשל בטעינת מדדי Azure SQL', { emptyOn: [204, 403] });
  },

  getAppServiceHealthMetrics(hours: number): Promise<AppServiceHealthMetricsDto | null> {
    return request(`Telemetry/app-service-health-metrics?hours=${hours}`, 'כשל בטעינת מדדי App Service', { emptyOn: [204, 403] });
  },

  getAzureServiceHealth(): Promise<AzureServiceHealthDto | null> {
    return request('Telemetry/azure-service-health', 'כשל בטעינת סטטוס Azure Service Health', { emptyOn: [204, 403] });
  },

  getAzureHealthMonthly(year: number, month: number): Promise<AzureHealthMonthlyDto | null> {
    return request(`Telemetry/azure-health-monthly?year=${year}&month=${month}`, 'כשל בטעינת מגמת בריאות Azure חודשית', { emptyOn: [403] });
  },

  // force=true (כפתור "הסבר מחדש") מדלג על ההסבר השמור ב-DB ומריץ ניתוח
  // AI טרי - אותו עיקרון בדיוק כמו diagnoseWithAgent על תקרית
  getAzureHealthNarrative(year: number, month: number, force = false): Promise<AzureHealthNarrativeDto> {
    return request(
      `Telemetry/azure-health-narrative?year=${year}&month=${month}${force ? '&force=true' : ''}`,
      'כשל בהפקת הסבר AI על בריאות Azure',
      { method: 'POST', timeoutMs: AI_TIMEOUT_MS });
  },

  // הסבר AI על חלון "24 שעות אחרונות" החי - בניגוד להסבר החודשי, אין קיבוע
  // תקופה (year/month), אז אין גם צורך בפרמטרים כאלה כאן; hours תואם למה
  // שכבר נשלח ל-sql-health-metrics/app-service-health-metrics הרגילים
  getSqlHealthNarrative(hours: number, force = false): Promise<AzureHealthNarrativeDto | null> {
    return request(
      `Telemetry/sql-health-narrative?hours=${hours}${force ? '&force=true' : ''}`,
      'כשל בהפקת הסבר AI על בריאות SQL',
      { method: 'POST', timeoutMs: AI_TIMEOUT_MS, emptyOn: [204] });
  },

  getAppServiceHealthNarrative(hours: number, force = false): Promise<AzureHealthNarrativeDto | null> {
    return request(
      `Telemetry/app-service-health-narrative?hours=${hours}${force ? '&force=true' : ''}`,
      'כשל בהפקת הסבר AI על בריאות App Service',
      { method: 'POST', timeoutMs: AI_TIMEOUT_MS, emptyOn: [204] });
  },

  getNetMishpatStatus(): Promise<GatewayDiagnosticResult> {
    return request('Telemetry/net-mishpat-status', 'כשל בבדיקת סטטוס נט המשפט');
  },
};
