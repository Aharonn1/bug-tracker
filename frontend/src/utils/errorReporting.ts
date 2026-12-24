import { incidentService } from '../api/incidentService';
import { getReportingTenantId } from './tenant';
import type { CreateIncidentDto } from '../types/bug.types';
import { ApiConnectivityError } from '../api/ApiConnectivityError';
import { ApiResponseError } from '../api/apiClient';
import { SessionExpiredError } from '../api/SessionExpiredError';
import { resolveSourceLocation } from './resolveSourceLocation';

export type SilentErrorCode =
  | 'CLIENT_UNHANDLED_ERROR'
  | 'CLIENT_UNHANDLED_REJECTION'
  | 'CLIENT_HANDLED_API_FAILURE';

// שגיאות דפדפן ידועות ורועשות שלא מעידות על באג אמיתי בקוד שלנו - לסנן כדי
// לא להציף את טבלת התקלות ב"רעש" לא רלוונטי
const NOISE_PATTERNS = [/ResizeObserver loop/i, /Script error\.?$/i];

// תור דיווחים שנכשלו לגמרי (השרת לא היה נגיש בכלל) - נשמר רק כדי לנסות
// שוב כשהחיבור חוזר. אין כאן שום דבר רגיש: אותם שדות בדיוק שכבר נשלחים
// לשרת בכל דיווח רגיל (קוד שגיאה, הודעה, stack trace, URL) - לא טוקן,
// לא סיסמה, לא תוכן טפסים
const QUEUE_STORAGE_KEY = 'bugtracker.pendingErrorReports';
const MAX_QUEUE_SIZE = 20;
const MAX_QUEUE_AGE_MS = 24 * 60 * 60 * 1000;

function isNoise(message: string): boolean {
  return NOISE_PATTERNS.some((pattern) => pattern.test(message));
}

interface QueuedReport {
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

function enqueue(dto: CreateIncidentDto) {
  const queue = readQueue();
  queue.push({ dto, queuedAt: Date.now() });
  writeQueue(queue);
}

async function trySend(dto: CreateIncidentDto): Promise<boolean> {
  try {
    await incidentService.create(dto);
    return true;
  } catch {
    return false;
  }
}

async function buildDto(
  errorCode: SilentErrorCode,
  message: string,
  stack?: string | null,
  extraContext?: Record<string, unknown>,
  traceId?: string
): Promise<CreateIncidentDto> {
  const location = await resolveSourceLocation(stack);

  return {
    tenantId: getReportingTenantId(),
    errorCode,
    errorMessage: message,
    stackTrace: stack ?? null,
    codeLocationFilePath: location?.filePath ?? null,
    codeLocationLine: location?.line ?? null,
    traceId: traceId ?? null,
    rawPayload: JSON.stringify({
      url: window.location.href,
      userAgent: navigator.userAgent,
      ...extraContext,
    }),
  };
}

// מדווח בשקט ברקע על תקלה - לא משנה את מה שהמשתמש רואה (ההודעה הידידותית
// שכבר מוצגת לו נשארת כמו שהיא). אם השרת עצמו לא נגיש כרגע (למשל נפילה
// מוחלטת), הדיווח נשמר מקומית וייעשה עליו ניסיון חוזר כשהחיבור יחזור.
// traceId הוא מזהה המעקב של הבקשה שנכשלה, אם התקלה באה מבקשה (ראו traceIdOf).
// extraContext מאפשר לצרף פרטים ספציפיים למקרה - למשל איזה אימייל ניסה
// להתחבר כשהכשל קרה לפני שהיה למשתמש טוקן (כדי לדעת "אצל מי" קרתה הבעיה)
export async function reportSilentError(
  errorCode: SilentErrorCode,
  message: string | null | undefined,
  stack?: string | null,
  extraContext?: Record<string, unknown>,
  traceId?: string
) {
  if (!message || isNoise(message)) return;

  const dto = await buildDto(errorCode, message, stack, extraContext, traceId);

  trySend(dto).then((ok) => {
    if (!ok) enqueue(dto);
  });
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
  const queue = readQueue();
  if (queue.length === 0) return;

  const now = Date.now();
  const fresh = queue.filter((item) => now - item.queuedAt < MAX_QUEUE_AGE_MS);

  const stillPending: QueuedReport[] = [];
  for (const item of fresh) {
    const ok = await trySend(item.dto);
    if (!ok) stillPending.push(item);
  }

  writeQueue(stillPending);
}
