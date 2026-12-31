import type { ClientTelemetryProbeDto, GatewayDiagnosticResult, InternetProviderDto, OfficeInternetNowDto, SaveInternetReportDto, TelemetryDiagnosticReport } from '../types/telemetry.types';
import { EXTERNAL_PING_ATTEMPTS } from '../hooks/useTelemetryProbe';
import { colors } from '../styles/theme';
import { describeGatewayStatus } from './describeConnection';
import type { SpeedResult } from './measureSpeed';

export interface InternetCheck {
  identity: InternetProviderDto | null;
  metrics: ClientTelemetryProbeDto | null;
  report: TelemetryDiagnosticReport | null;
  download: SpeedResult | null;
  upload: SpeedResult | null;
  gateway: GatewayDiagnosticResult | null;
  office: OfficeInternetNowDto | null;
}

export interface InternetVerdict {
  title: string;
  text: string;
  color: string;
}

// אותם ספים כמו בשרת (TelemetryAnalysisService). מתחתם האבחנה של השרת מדברת על המחשב, לא על הרשת
const SLOW_LATENCY_MS = 400;
const MIN_PING_FAILURES = 2;
const SLOW_DOWNLOAD_MBPS = 3;
const SLOW_UPLOAD_MBPS = 1;

const hasNetworkProblem = (metrics: ClientTelemetryProbeDto) =>
  metrics.latencyMs >= SLOW_LATENCY_MS || metrics.pingFailures >= MIN_PING_FAILURES;

const dropped = (r: SpeedResult) => r.successCount < r.totalAttempts;

// שורה אחת שעונה על "האינטרנט שלי בסדר, ואם לא, אצל מי הבעיה", מהחמור לקל
export function summarizeInternet({ metrics, report, download, upload, gateway }: InternetCheck): InternetVerdict {
  if (metrics && report && hasNetworkProblem(metrics)) {
    return {
      title: report.summaryTitle,
      text: report.actionableRecommendation,
      color: report.statusColor === 'Red' ? colors.dangerSoft : colors.warningSoft,
    };
  }

  const speeds = [download, upload].filter((r): r is SpeedResult => r !== null);
  if (speeds.some(dropped)) {
    return {
      title: 'יש ניתוקים בחיבור',
      text: 'חלק מההעברות נקטעו באמצע. כדאי לנסות כבל במקום Wi-Fi, ואם זה חוזר לפנות לספק האינטרנט עם הדוח.',
      color: colors.dangerSoft,
    };
  }

  const slow = [
    (download?.mbps ?? Infinity) < SLOW_DOWNLOAD_MBPS && 'ההורדה',
    (upload?.mbps ?? Infinity) < SLOW_UPLOAD_MBPS && 'ההעלאה',
  ].filter(Boolean);
  if (slow.length > 0) {
    return {
      title: `האינטרנט עובד, אבל ${slow.join(' ו')} ${slow.length > 1 ? 'איטיות' : 'איטית'}`,
      text: 'קבצים כבדים ייקחו הרבה זמן. כדאי לסגור הורדות אחרות ולנסות כבל, ואם זה לא עוזר לפנות לספק האינטרנט עם הדוח.',
      color: colors.warningSoft,
    };
  }

  if (speeds.some((r) => r.unstable)) {
    return {
      title: 'האינטרנט עובד, אבל המהירות לא יציבה',
      text: 'המהירות קופצת בין ניסיון לניסיון. ב-Wi-Fi כדאי להתקרב לנתב או לנסות כבל.',
      color: colors.warningSoft,
    };
  }

  if (!metrics || !download || !upload) {
    return {
      title: 'חלק מהבדיקות לא הושלמו',
      text: 'במה שכן נבדק לא נמצאה בעיה. אפשר לנסות שוב בעוד דקה.',
      color: colors.warningSoft,
    };
  }

  if (gateway?.status === 'Down' || gateway?.status === 'Degraded') {
    return {
      title: 'האינטרנט שלך תקין, אבל נט המשפט לא מגיב כרגיל',
      text: 'התקלה במערכת נט המשפט, לא אצלך. אין צורך לפנות לספק האינטרנט.',
      color: colors.warningSoft,
    };
  }

  return { title: 'האינטרנט שלך תקין', text: 'המהירות, זמן התגובה והיציבות טובים לעבודה רגילה.', color: colors.successSoft };
}

// "רק אצלי או בכל המשרד". ההשוואה היא של זמן תגובה וניתוקים, שנבדקים אצל כולם בכל כניסה לאתר
export function compareToOffice({ metrics, report, office }: Pick<InternetCheck, 'metrics' | 'report' | 'office'>): string {
  if (!office) return 'לא ניתן להשוות כרגע.';
  const { colleaguesChecked: checked, colleaguesWithProblem: bad } = office;
  if (checked === 0) return 'אין למי להשוות: אף עובד אחר מהמשרד לא נבדק בשעה האחרונה דרך אותו ספק.';

  const mine = metrics !== null && report !== null && hasNetworkProblem(metrics) && report.isIssueLocalToClient;
  const others = `${bad} מתוך ${checked} עובדים אחרים שנבדקו בשעה האחרונה`;
  if (mine && bad === 0) return `כנראה רק אצלך: אין בעיה אצל ${checked} עובדים אחרים שנבדקו בשעה האחרונה. כדאי לבדוק את המחשב, הכבל או ה-Wi-Fi שלך.`;
  if (mine) return `לא רק אצלך: גם אצל ${others} יש בעיה. כדאי לבדוק את הנתב או לפנות לספק.`;
  if (bad > 0) return `אצלך תקין, אבל אצל ${others} יש בעיה.`;
  return `תקין גם אצלך וגם אצל ${checked} עובדים אחרים שנבדקו בשעה האחרונה.`;
}

// null = לא התקבלה אף תשובה
export const formatPing = (latencyMs: number | null | undefined, failures: number, attempts: number) =>
  latencyMs === null || latencyMs === undefined || failures >= attempts ? 'אין תגובה' : `${Math.round(latencyMs)}ms`;

export function pingRows(metrics: ClientTelemetryProbeDto): [string, string][] {
  const externalFailures = metrics.externalPingFailures ?? 0;
  return [
    ['זמן תגובה מול האתר שלנו', formatPing(metrics.latencyMs, metrics.pingFailures, metrics.pingAttempts)],
    ['זמן תגובה מול Google', formatPing(metrics.externalLatencyMs, externalFailures, EXTERNAL_PING_ATTEMPTS)],
    ['ניתוקים מול האתר שלנו', `${metrics.pingFailures} מתוך ${metrics.pingAttempts}`],
    ['ניתוקים מול Google', `${externalFailures} מתוך ${EXTERNAL_PING_ATTEMPTS}`],
  ];
}

const CONNECTION_TYPES: Record<string, string> = { wifi: 'Wi-Fi', ethernet: 'כבל', cellular: 'סלולר' };

// רק חלק מהדפדפנים (בעיקר באנדרואיד) מגלים לאתר אם זה Wi-Fi או כבל
export const connectionType = (): string =>
  CONNECTION_TYPES[(navigator as { connection?: { type?: string } }).connection?.type ?? ''] ?? 'הדפדפן לא מגלה';

export const identityRows = (identity: InternetProviderDto | null): [string, string][] => [
  ['ספק האינטרנט', identity?.provider ?? (identity?.listError ? `רשימת הספקים לא נטענה (${identity.listError})` : 'לא ידוע')],
  ['כתובת האינטרנט (IP)', identity?.ipAddress ?? 'לא ידוע'],
  ['Wi-Fi או כבל', connectionType()],
];

const speedText = (r: SpeedResult | null) =>
  !r ? 'לא נבדק'
    : r.mbps === null ? 'כל הניסיונות נכשלו'
    : `${r.mbps.toFixed(1)} Mbps (${r.minMbps!.toFixed(1)}-${r.maxMbps!.toFixed(1)}), ${r.successCount} מתוך ${r.totalAttempts} ניסיונות הצליחו`;

// מה שנשמר בשרת. השרת מוסיף לבד את השעה, הספק, המשרד והעובד
export const toSavedReport = (check: InternetCheck, automatic: boolean): SaveInternetReportDto => ({
  verdict: summarizeInternet(check).title,
  automatic,
  latencyMs: check.metrics && check.metrics.pingFailures < check.metrics.pingAttempts ? check.metrics.latencyMs : null,
  externalLatencyMs: check.metrics?.externalLatencyMs ?? null,
  pingAttempts: check.metrics?.pingAttempts ?? 0,
  pingFailures: check.metrics?.pingFailures ?? 0,
  downloadMbps: check.download?.mbps ?? null,
  uploadMbps: check.upload?.mbps ?? null,
  gatewayStatus: check.gateway?.status ?? null,
});

export function buildInternetReport(check: InternetCheck, checkedAt: Date): string {
  const verdict = summarizeInternet(check);
  const rows: [string, string][] = [
    ...identityRows(check.identity),
    ['מהירות הורדה', speedText(check.download)],
    ['מהירות העלאה', speedText(check.upload)],
    ...(check.metrics ? pingRows(check.metrics) : []),
    ['המשרד', compareToOffice(check)],
    ['מערכות חיצוניות', check.gateway ? describeGatewayStatus(check.gateway.status).label : 'נט המשפט לא נבדק'],
  ];
  return [
    `דוח אינטרנט, ${checkedAt.toLocaleString('he-IL', { dateStyle: 'short', timeStyle: 'short' })}`,
    `${verdict.title}. ${verdict.text}`,
    '',
    ...rows.map(([label, value]) => `${label}: ${value}`),
  ].join('\n');
}
