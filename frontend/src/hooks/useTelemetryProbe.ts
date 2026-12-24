import { useState, useCallback } from 'react';
import { telemetryService } from '../api/telemetryService';
import type { ClientTelemetryProbeDto, ExternalConnectivityResult, TelemetryDiagnosticReport } from '../types/telemetry.types';
import { API_BASE_URL } from '../config';
import { getReportingTenantId } from '../utils/tenant';
import { reportHandledApiFailure } from '../utils/errorReporting';

// /health ולא /api/Bugs בכוונה - זה endpoint קליל וללא אימות, בדיוק בשביל
// מדידת latency טהורה. פינג ל-endpoint עסקי כבד (עם אימות ושאילתת DB מלאה)
// גרם בעבר ל"לולאה עצמית": 15 בקשות כבדות ומקבילות מנפחות את זמן התגובה,
// שגורם לזיהוי שגוי של "רשת איטית", שיוצר תקרית - בכל טעינת דף מחדש.
// PING_ATTEMPTS ירד מ-15 ל-5: הבדיקה רצה אצל כל משתמש בכל טעינת דף, וכל ping
// נספר במגבלת 300 הבקשות לדקה לכתובת IP (ראו Program.cs) - משרד שלם יושב
// מאחורי IP אחד, אז 15 לכל כניסה הביאו משרד גדול למגבלה כבר בשעת הבוקר.
// הראשון לא נספר בממוצע, כך שנשארות 4 מדידות אמיתיות
const LATENCY_PING_URL = `${API_BASE_URL}/health`;
const PING_ATTEMPTS = 5;
const PING_TIMEOUT_MS = 4000;

// אותו URL בדיוק ש-Chrome עצמו משתמש בו פנימית כדי לבדוק "האם יש בכלל
// אינטרנט" (captive portal detection) - קליל (0 בייטים), מופץ גלובלית,
// ולא קשור בשום צורה לשרתים שלנו. המטרה: להבדיל בין "הרשת שלי תקולה"
// (גם הפינג לכאן יהיה איטי/ייכשל) לבין "דווקא השרת שלנו איטי" (כאן
// יהיה מהיר, אבל ה-ping הפנימי למעלה איטי)
const EXTERNAL_PING_URL = 'https://www.gstatic.com/generate_204';
const EXTERNAL_PING_ATTEMPTS = 3;

function measureExecutionLagMs(): Promise<number> {
  return new Promise((resolve) => {
    const start = performance.now();
    setTimeout(() => resolve(performance.now() - start), 0);
  });
}

// ניסיון תקשורת בודד - לעולם לא נכשל (throw), רק מחזיר null כשהוא נכשל/נתקע,
// כדי שאובדן חיבור אמיתי ייספר כניתוק ולא יפיל את כל הבדיקה
async function pingOnce(): Promise<number | null> {
  const controller = new AbortController();
  const timeoutId = setTimeout(() => controller.abort(), PING_TIMEOUT_MS);
  const start = performance.now();
  try {
    await fetch(LATENCY_PING_URL, {
      method: 'GET',
      cache: 'no-store',
      signal: controller.signal,
    });
    return performance.now() - start;
  } catch {
    return null;
  } finally {
    clearTimeout(timeoutId);
  }
}

// כמה ניסיונות תקשורת רצופים (כמו ping -c) - ולכן באמת ברצף (await בתוך
// הלולאה, לא Promise.all) ולא במקביל: הניסיון הראשון לפעמים כולל עלות
// חד-פעמית של פתיחת חיבור (TCP/TLS קר) שלא משקפת latency יציב, ובריצה
// במקביל העלות הזו הייתה עלולה "להידבק" לכמה ניסיונות בו-זמנית במקום
// להתבודד באחד. מוציאים את התוצאה הראשונה מהממוצע (לא מספירת הכשלים
// עצמה) כדי שחיבור-קר בודד לא יטה את הממוצע כלפי מעלה
async function measureConnectivity(): Promise<{ latencyMs: number; pingAttempts: number; pingFailures: number }> {
  const results: (number | null)[] = [];
  for (let i = 0; i < PING_ATTEMPTS; i++) {
    results.push(await pingOnce());
  }

  const successful = results.filter((r): r is number => r !== null);
  const pingFailures = PING_ATTEMPTS - successful.length;

  const [, ...restResults] = results;
  const warmSuccessful = restResults.filter((r): r is number => r !== null);
  const samplesForAverage = warmSuccessful.length > 0 ? warmSuccessful : successful;
  const latencyMs =
    samplesForAverage.length > 0
      ? samplesForAverage.reduce((sum, v) => sum + v, 0) / samplesForAverage.length
      : null;

  return { latencyMs: latencyMs ?? PING_TIMEOUT_MS, pingAttempts: PING_ATTEMPTS, pingFailures };
}

// כמו pingOnce, אבל mode: 'no-cors' - gstatic.com לא שולח
// Access-Control-Allow-Origin, אז הדפדפן לא נותן לקוד לקרוא את תוכן
// התשובה (status/body). זה בסדר גמור כאן: לא צריך לקרוא כלום, רק למדוד
// כמה זמן לקח לבקשה להשלים - וזה עובד גם על "opaque response"
async function pingExternalOnce(): Promise<number | null> {
  const controller = new AbortController();
  const timeoutId = setTimeout(() => controller.abort(), PING_TIMEOUT_MS);
  const start = performance.now();
  try {
    await fetch(EXTERNAL_PING_URL, {
      method: 'GET',
      mode: 'no-cors',
      cache: 'no-store',
      signal: controller.signal,
    });
    return performance.now() - start;
  } catch {
    return null;
  } finally {
    clearTimeout(timeoutId);
  }
}

async function measureExternalConnectivity(): Promise<ExternalConnectivityResult> {
  const results = await Promise.all(Array.from({ length: EXTERNAL_PING_ATTEMPTS }, () => pingExternalOnce()));
  const successful = results.filter((r): r is number => r !== null);
  const pingFailures = EXTERNAL_PING_ATTEMPTS - successful.length;
  const latencyMs = successful.length > 0 ? successful.reduce((sum, v) => sum + v, 0) / successful.length : null;

  return { latencyMs, pingAttempts: EXTERNAL_PING_ATTEMPTS, pingFailures };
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
  // כשל בודד רגיל ברשת סלולרית - אותו סף כמו בשרת (TelemetryAnalysisService)
  if (dto.pingFailures >= 2) {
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

      const [connectivity, executionLagMs, frameJankMs, external] = await Promise.all([
        measureConnectivity(),
        measureExecutionLagMs(),
        measureFrameJankMs(),
        measureExternalConnectivity(),
      ]);

      setExternalConnectivity(external);

      const connection = (navigator as any).connection;

      const probeDto: ClientTelemetryProbeDto = {
        tenantId: getReportingTenantId(),
        stationId: null,
        latencyMs: connectivity.latencyMs,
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
      };

      setMetrics(probeDto);

      try {
        setReport(await telemetryService.probe(probeDto));
      } catch {
        // השרת שלנו לא הגיב - כבר יש לנו מקומית את תוצאות ה-ping,
        // אז נציג אבחנה מבוססת עליהן במקום להסתיר את הבאנר
        setReport(buildFallbackReport(probeDto));
      }
    } catch (err: any) {
      setError(err.message || 'כשל בבדיקת איכות החיבור');
      reportHandledApiFailure(err);
    } finally {
      setLoading(false);
    }
  }, []);

  return { report, metrics, externalConnectivity, loading, error, runProbe };
};
