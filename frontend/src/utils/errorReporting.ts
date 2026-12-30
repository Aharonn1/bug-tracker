import { incidentService } from '../api/incidentService';
import { getReportingTenantId } from './tenant';
import type { CreateIncidentDto } from '../types/bug.types';
import { ApiConnectivityError } from '../api/ApiConnectivityError';
import { ApiResponseError } from '../api/apiClient';
import { SessionExpiredError } from '../api/SessionExpiredError';
import { resolveSourceLocation } from './resolveSourceLocation';

export type SilentErrorCode =
  | 'CLIENT_JS_CRASH'
  | 'CLIENT_UNHANDLED_ERROR'
  | 'CLIENT_UNHANDLED_REJECTION'
  | 'CLIENT_HANDLED_API_FAILURE';

// שגיאות דפדפן ידועות ורועשות שלא מעידות על באג אמיתי בקוד שלנו - לסנן כדי
// לא להציף את טבלת התקלות ב"רעש" לא רלוונטי
const NOISE_PATTERNS = [/ResizeObserver loop/i, /Script error\.?$/i];

// כל דיווח נשמר כאן לפני השליחה ונמחק רק אחרי שהשרת קיבל אותו, כדי שלא
// יאבד כשהשרת לא נגיש או כשהמשתמש מרענן את העמוד באמצע. אין כאן שום דבר רגיש: אותם שדות בדיוק שכבר נשלחים
// לשרת בכל דיווח רגיל (קוד שגיאה, הודעה, stack trace, URL) - לא טוקן,
// לא סיסמה, לא תוכן טפסים
const QUEUE_STORAGE_KEY = 'bugtracker.pendingErrorReports';
const MAX_QUEUE_SIZE = 20;
const MAX_QUEUE_AGE_MS = 24 * 60 * 60 * 1000;

function isNoise(message: string): boolean {
  return NOISE_PATTERNS.some((pattern) => pattern.test(message));
}

interface QueuedReport {
  id: string;
  dto: CreateIncidentDto;
  queuedAt: number;
}

function readQueue(): QueuedReport[] {
  try {
    const raw = localStorage.getItem(QUEUE_STORAGE_KEY);
    return raw ? JSON.parse(raw) : [];
  } catch {
    return [];
  }
}

function writeQueue(queue: QueuedReport[]) {
  try {
    localStorage.setItem(QUEUE_STORAGE_KEY, JSON.stringify(queue.slice(-MAX_QUEUE_SIZE)));
  } catch {
    // localStorage לא זמין (מצב פרטי, חסימת cookies וכו') - אין מה לעשות
  }
}

function removeFromQueue(id: string) {
  writeQueue(readQueue().filter((item) => item.id !== id));
}

function saveToQueue(report: QueuedReport) {
  writeQueue([...readQueue().filter((item) => item.id !== report.id), report]);
}

// דיווחים שנשלחים ברגע זה, כדי שהניסיון החוזר התקופתי לא ישלח אותם פעמיים
const sending = new Set<string>();

async function trySend({ id, dto }: QueuedReport): Promise<boolean> {
  sending.add(id);
  try {
    await incidentService.create(dto);
    removeFromQueue(id);
    return true;
  } catch {
    return false;
  } finally {
    sending.delete(id);
  }
}

// מדווח בשקט ברקע על תקלה - לא משנה את מה שהמשתמש רואה (ההודעה הידידותית
// שכבר מוצגת לו נשארת כמו שהיא). אם השרת לא נגיש כרגע, הדיווח נשאר שמור
// בדפדפן וייעשה עליו ניסיון חוזר כשהחיבור יחזור. מחזיר האם השרת קיבל אותו.
// traceId הוא מזהה המעקב של הבקשה שנכשלה, אם התקלה באה מבקשה (ראו traceIdOf).
// extraContext מאפשר לצרף פרטים ספציפיים למקרה - למשל איזה אימייל ניסה
// להתחבר כשהכשל קרה לפני שהיה למשתמש טוקן (כדי לדעת "אצל מי" קרתה הבעיה)
export async function reportSilentError(
  errorCode: SilentErrorCode,
  message: string | null | undefined,
  stack?: string | null,
  extraContext?: Record<string, unknown>,
  traceId?: string
): Promise<boolean> {
  if (!message || isNoise(message)) return false;

  const report: QueuedReport = {
    id: crypto.randomUUID(),
    queuedAt: Date.now(),
    dto: {
      tenantId: getReportingTenantId(),
      errorCode,
      errorMessage: message,
      stackTrace: stack ?? null,
      traceId: traceId ?? null,
      rawPayload: JSON.stringify({
        url: window.location.href,
        userAgent: navigator.userAgent,
        // הדיווח יכול להגיע לשרת הרבה אחרי התקלה
        occurredAt: new Date().toISOString(),
        ...extraContext,
      }),
    },
  };

  // נשמר עוד לפני פענוח המיקום, שמוריד קובץ גדול ויכול להימשך
  sending.add(report.id);
  saveToQueue(report);
  const location = await resolveSourceLocation(stack);
  report.dto.codeLocationFilePath = location?.filePath ?? null;
  report.dto.codeLocationLine = location?.line ?? null;
  saveToQueue(report);

  return trySend(report);
}

export function traceIdOf(err: unknown): string | undefined {
  return err instanceof ApiConnectivityError || err instanceof ApiResponseError ? err.traceId : undefined;
}

// עטיפה נוחה לכשלי API שה-UI כבר מטפל בהם בחן (מציג הודעת שגיאה, לא קורס) -
// מרכזת גם את החילוץ של message/stack מה-catch וגם את הבדיקה שזו לא פקיעת
// session (שם דיווח כתקרית הוא רעש: זו התנהגות צפויה, לא באג)
export function reportHandledApiFailure(err: unknown) {
  if (err instanceof SessionExpiredError) return;
  const message = err instanceof Error ? err.message : String(err);
  // כשל רשת או תשובת שגיאה מהשרת הם לא באג בקוד הדפדפן, אז אין stack לפענח.
  // הפענוח מוריד מפת קוד של מאות KB, בדיוק כשהרשת של הלקוח חלשה
  if (err instanceof ApiConnectivityError || err instanceof ApiResponseError) {
    reportSilentError('CLIENT_HANDLED_API_FAILURE', message, null,
      err instanceof ApiResponseError ? { request: err.request } : undefined, err.traceId);
    return;
  }
  const stack = err instanceof Error ? err.stack : undefined;
  reportSilentError('CLIENT_HANDLED_API_FAILURE', message, stack);
}

// מנסה לשלוח מחדש דיווחים שנתקעו בתור המקומי - נקרא בעליית האפליקציה
// ובכל פעם שהדפדפן חוזר online. דיווחים ישנים מדי (מעל 24 שעות) נזרקים
// בלי ניסיון, כי עד אז הם כבר לא רלוונטיים לאבחון
export async function flushPendingReports() {
  const oldest = Date.now() - MAX_QUEUE_AGE_MS;
  const queue = readQueue();
  const fresh = queue.filter((item) => item.queuedAt > oldest);
  if (fresh.length < queue.length) writeQueue(fresh);

  for (const report of fresh) {
    if (!sending.has(report.id)) await trySend(report);
  }
}
