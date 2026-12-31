import { expect, it } from 'vitest';
import type { ClientTelemetryProbeDto, TelemetryDiagnosticReport } from '../types/telemetry.types';
import { buildInternetReport, compareToOffice, summarizeInternet, type InternetCheck } from './internetSummary';

const speed = (mbps: number, { unstable = false, successCount = 5 } = {}) =>
  ({ successCount, totalAttempts: 5, mbps, minMbps: mbps, maxMbps: mbps, unstable });
const probe = (values: Partial<ClientTelemetryProbeDto> = {}) =>
  ({ latencyMs: 40, pingAttempts: 5, pingFailures: 0, externalLatencyMs: 20, externalPingFailures: 0, ...values }) as ClientTelemetryProbeDto;
const serverSays = (summaryTitle: string) =>
  ({ statusColor: 'Yellow', summaryTitle, actionableRecommendation: '' }) as TelemetryDiagnosticReport;

const good: InternetCheck = {
  identity: { provider: 'הוט', ipAddress: '192.0.2.7' },
  metrics: probe(),
  report: serverSays('עמדה זו חלשה מבחינה חומרתית'),
  download: speed(50),
  upload: speed(10),
  gateway: { status: 'Healthy', latencyMs: 90, httpCode: 200, packetLoss: '0%' },
  office: { colleaguesChecked: 4, colleaguesWithProblem: 0 },
};
const title = (change: Partial<InternetCheck>) => summarizeInternet({ ...good, ...change }).title;

it('does not blame the internet for a weak computer', () => {
  expect(title({})).toBe('האינטרנט שלך תקין');
});

it('uses the server diagnosis when the response time is bad', () => {
  expect(title({ metrics: probe({ latencyMs: 900 }), report: serverSays('האתר שלנו מגיב לאט כרגע') })).toBe('האתר שלנו מגיב לאט כרגע');
});

it.each<[string, Partial<InternetCheck>]>([
  ['יש ניתוקים בחיבור', { download: speed(50, { successCount: 4 }) }],
  ['האינטרנט עובד, אבל ההעלאה איטית', { upload: speed(0.5) }],
  ['האינטרנט עובד, אבל ההורדה וההעלאה איטיות', { download: speed(1), upload: speed(0.5) }],
  ['האינטרנט עובד, אבל המהירות לא יציבה', { download: speed(50, { unstable: true }) }],
  ['חלק מהבדיקות לא הושלמו', { upload: null }],
  ['האינטרנט שלך תקין, אבל נט המשפט לא מגיב כרגיל', { gateway: { ...good.gateway!, status: 'Down' } }],
])('says "%s"', (expected, change) => {
  expect(title(change)).toBe(expected);
});

it.each<[string, number, number, number]>([
  ['כנראה רק אצלך', 900, 4, 0],
  ['לא רק אצלך', 900, 4, 3],
  ['אצלך תקין, אבל', 40, 4, 3],
  ['תקין גם אצלך', 40, 4, 0],
  ['אין למי להשוות', 900, 0, 0],
])('compares to the office: "%s"', (expected, latencyMs, colleaguesChecked, colleaguesWithProblem) => {
  const report = { ...serverSays('x'), isIssueLocalToClient: true };
  expect(compareToOffice({ metrics: probe({ latencyMs }), report, office: { colleaguesChecked, colleaguesWithProblem } })).toContain(expected);
});

it('says when the server has no provider list, instead of "unknown"', () => {
  const report = buildInternetReport({ ...good, identity: { provider: null, ipAddress: '192.0.2.7', listError: 'HTTP 403' } }, new Date());
  expect(report).toContain('רשימת הספקים לא נטענה (HTTP 403)');
});

it('puts everything the provider needs in the report', () => {
  const report = buildInternetReport(good, new Date());
  for (const text of ['הוט', '192.0.2.7', '50.0 Mbps', '10.0 Mbps', '40ms', '20ms', 'נט המשפט מגיב כצפוי']) expect(report).toContain(text);
});
