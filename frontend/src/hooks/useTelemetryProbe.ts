import { useState, useCallback } from 'react';
import { telemetryService } from '../api/telemetryService';
import type { ClientTelemetryProbeDto, ExternalConnectivityResult, TelemetryDiagnosticReport } from '../types/telemetry.types';
import { API_BASE_URL } from '../config';
import { getReportingTenantId } from '../utils/tenant';
import { reportHandledApiFailure } from '../utils/errorReporting';

// הכתובת הראשית של השרת, שעונה בלי לגעת במסד. לא /health: הוא בודק גם את
// המסד, ומסד איטי נראה ללקוח כמו "האינטרנט שלך איטי". ולא קריאה עסקית כמו
// /api/Bugs, שמעמיסה על השרת וכך יוצרת בעצמה את האיטיות שהיא מודדת.
// PING_ATTEMPTS ירד מ-15 ל-5: הבדיקה רצה אצל כל משתמש בכל טעינת דף, וכל ping
// נספר במגבלת 300 הבקשות לדקה לכתובת IP (ראו Program.cs) - משרד שלם יושב
// מאחורי IP אחד, אז 15 לכל כניסה הביאו משרד גדול למגבלה כבר בשעת הבוקר.
// הראשון לא נספר בממוצע, כך שנשארות 4 מדידות אמיתיות
const LATENCY_PING_URL = `${API_BASE_URL}/`;
const PING_ATTEMPTS = 5;
const PING_TIMEOUT_MS = 4000;

// אותו URL בדיוק ש-Chrome עצמו משתמש בו פנימית כדי לבדוק "האם יש בכלל
// אינטרנט" (captive portal detection) - קליל (0 בייטים), מופץ גלובלית,
// ולא קשור בשום צורה לשרתים שלנו. המטרה: להבדיל בין "הרשת שלי תקולה"
// (גם הפינג לכאן יהיה איטי/ייכשל) לבין "דווקא השרת שלנו איטי" (כאן
// יהיה מהיר, אבל ה-ping הפנימי למעלה איטי)
const EXTERNAL_PING_URL = 'https://www.gstatic.com/generate_204';
export const EXTERNAL_PING_ATTEMPTS = 3;

function measureExecutionLagMs(): Promise<number> {
  return new Promise((resolve) => {
    const start = performance.now();
    setTimeout(() => resolve(performance.now() - start), 0);
  });
}

// ניסיון תקשורת בודד - לעולם לא נכשל (throw), רק מחזיר null כשהוא נכשל/נתקע,
// כדי שאובדן חיבור אמיתי ייספר כניתוק ולא יפיל את כל הבדיקה
async function pingOnce(url: string, mode: RequestMode): Promise<number | null> {
  const controller = new AbortController();
  const timeoutId = setTimeout(() => controller.abort(), PING_TIMEOUT_MS);
  const start = performance.now();
  try {
    await fetch(url, { method: 'GET', mode, cache: 'no-store', signal: controller.signal });
    return performance.now() - start;
  } catch {
    return null;
  } finally {
    clearTimeout(timeoutId);
  }
}

// ברצף ולא במקביל (כמו ping -c): הניסיון הראשון כולל גם את פתיחת החיבור, ולכן
// לא נכנס לממוצע. במקביל, הזמן הזה היה נדבק לכמה ניסיונות. כישלון נספר תמיד
async function measurePings(url: string, attempts: number, mode: RequestMode): Promise<ExternalConnectivityResult> {
  const results: (number | null)[] = [];
  for (let i = 0; i < attempts; i++) {
    results.push(await pingOnce(url, mode));
  }

  const isSuccess = (r: number | null): r is number => r !== null;
  const successful = results.filter(isSuccess);
  const warm = results.slice(1).filter(isSuccess);
  const samples = warm.length > 0 ? warm : successful;

  return {
    latencyMs: samples.length > 0 ? samples.reduce((sum, v) => sum + v, 0) / samples.length : null,
    pingAttempts: attempts,
    pingFailures: attempts - successful.length,
  };
}

// שיא זמן הפריים על פני חלון דגימה קצר - קפיצות גבוהות מרמזות על גימגום תצוגה
// (למשל חיבור RDP/Citrix איטי), לא רק על עומס מעבד רגיל. אם הטאב ברקע
// requestAnimationFrame מוקפא לגמרי, ולכן מדלגים על המדידה כדי לא לקבל false positive.
function measureFrameJankMs(sampleWindowMs = 600): Promise<number | null> {
  return new Promise((resolve) => {
    if (document.hidden) {
      resolve(null);
      return;
    }

    const frameDeltas: number[] = [];
    let last = performance.now();
    const start = last;

    function tick(now: number) {
      frameDeltas.push(now - last);
      last = now;
      if (now - start < sampleWindowMs) {
        requestAnimationFrame(tick);
      } else {
        resolve(Math.max(...frameDeltas));
      }
    }

    requestAnimationFrame(tick);
  });
}

// כשגם השרת שלנו לא עונה, אי אפשר לבקש ממנו אבחנה - אבל כבר יש לנו מקומית
// את תוצאות ה-ping, אז אפשר לבנות אבחנה בסיסית בלי להסתיר את הבאנר לגמרי
function buildFallbackReport(dto: ClientTelemetryProbeDto): TelemetryDiagnosticReport {
  // כשל בודד רגיל ברשת סלולרית - אותו סף כמו בשרת (TelemetryAnalysisService).
  // אם Google עונה, האינטרנט עובד והבעיה אצלנו
  if (dto.pingFailures >= 2 && dto.externalPingFailures > 0) {
    const lossPercent = Math.round((100 * dto.pingFailures) / dto.pingAttempts);
    return {
      statusColor: 'Red',
      summaryTitle: 'זוהו ניתוקים חוזרים בחיבור האינטרנט',
      actionableRecommendation: `מתוך ${dto.pingAttempts} ניסיונות תקשורת, ${dto.pingFailures} נכשלו לגמרי (כ-${lossPercent}% אובדן חבילות), וגם השרת שלנו לא הצליח להגיב. ייתכן שזו בעיה אצל ספק האינטרנט (ISP) שלך - מומלץ לבדוק את קו האינטרנט או לפנות לספק.`,
      isIssueLocalToClient: true,
      isFixableByRestart: false,
    };
  }

  return {
    statusColor: 'Yellow',
    summaryTitle: 'לא ניתן להתחבר לשרת כרגע',
    actionableRecommendation: 'הרשת שלך נראית תקינה, אך השרת שלנו לא הגיב. ייתכן שמדובר בתקלה זמנית אצלנו - נסו שוב בעוד מספר דקות.',
    isIssueLocalToClient: false,
    isFixableByRestart: false,
  };
}

export interface ConnectionProbe {
  metrics: ClientTelemetryProbeDto;
  report: TelemetryDiagnosticReport;
  external: ExternalConnectivityResult;
}

export async function probeConnection(): Promise<ConnectionProbe> {
  const [connectivity, executionLagMs, frameJankMs, external] = await Promise.all([
    measurePings(LATENCY_PING_URL, PING_ATTEMPTS, 'cors'),
    measureExecutionLagMs(),
    measureFrameJankMs(),
    // gstatic לא מתיר לקרוא את התשובה מאתר אחר, אבל כאן רק מודדים זמן
    measurePings(EXTERNAL_PING_URL, EXTERNAL_PING_ATTEMPTS, 'no-cors'),
  ]);

  const connection = (navigator as any).connection;

  const metrics: ClientTelemetryProbeDto = {
    tenantId: getReportingTenantId(),
    stationId: null,
    latencyMs: connectivity.latencyMs ?? PING_TIMEOUT_MS,
    effectiveConnectionType: connection?.effectiveType ?? null,
    downlinkSpeedMbps: connection?.downlink ?? null,
    executionLagMs,
    frameJankMs,
    hardwareConcurrency: navigator.hardwareConcurrency ?? null,
    deviceMemoryGb: (navigator as any).deviceMemory ?? null,
    pingAttempts: connectivity.pingAttempts,
    pingFailures: connectivity.pingFailures,
    userAgent: navigator.userAgent,
    currentUrl: window.location.href,
    externalLatencyMs: external.latencyMs,
    externalPingFailures: external.pingFailures,
  };

  try {
    return { metrics, external, report: await telemetryService.probe(metrics) };
  } catch {
    // השרת שלנו לא הגיב - כבר יש לנו מקומית את תוצאות ה-ping,
    // אז נציג אבחנה מבוססת עליהן במקום להסתיר את הבאנר
    return { metrics, external, report: buildFallbackReport(metrics) };
  }
}

export const useTelemetryProbe = () => {
  const [report, setReport] = useState<TelemetryDiagnosticReport | null>(null);
  const [metrics, setMetrics] = useState<ClientTelemetryProbeDto | null>(null);
  const [externalConnectivity, setExternalConnectivity] = useState<ExternalConnectivityResult | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const runProbe = useCallback(async () => {
    try {
      setLoading(true);
      setError(null);

      const probe = await probeConnection();
      setMetrics(probe.metrics);
      setExternalConnectivity(probe.external);
      setReport(probe.report);
      return probe;
    } catch (err: any) {
      setError(err.message || 'כשל בבדיקת איכות החיבור');
      reportHandledApiFailure(err);
      return null;
    } finally {
      setLoading(false);
    }
  }, []);

  return { report, metrics, externalConnectivity, loading, error, runProbe };
};
