import { API_BASE_URL, tenantHeaders } from '../config';
import { ApiConnectivityError } from './ApiConnectivityError';
import { throwIfSessionExpired } from './sessionGuard';

const DEFAULT_TIMEOUT_MS = 30_000;
// ניתוח AI רץ בשרת עד כמה דקות, ותשובה איטית שם היא לא תקלת רשת
export const AI_TIMEOUT_MS = 180_000;

export const NETWORK_ERROR_MESSAGE = 'לא ניתן להתחבר לשרת - בדוק את חיבור האינטרנט שלך ונסה שוב';
export const TIMEOUT_ERROR_MESSAGE = 'השרת לא הגיב בזמן - ייתכן שהחיבור לאינטרנט חלש. נסה שוב';

// השרת ענה, אבל בשגיאה. request מזהה את הקריאה בדיווח התקלה: ה-stack תמיד
// מצביע על הקובץ הזה, אז הוא לא עוזר לדעת מה נכשל
export class ApiResponseError extends Error {
  readonly status: number;
  readonly request: string;
  readonly traceId: string;

  constructor(message: string, status: number, request: string, traceId: string) {
    super(message);
    this.name = 'ApiResponseError';
    this.status = status;
    this.request = request;
    this.traceId = traceId;
  }
}

interface SendOptions {
  method?: 'GET' | 'POST' | 'PATCH' | 'DELETE';
  body?: unknown;
  tenantId?: string;
  timeoutMs?: number;
}

export interface RawResponse {
  status: number;
  ok: boolean;
  // null כשהתשובה ריקה או לא JSON
  data: any;
  traceId: string;
}

function randomHex(bytes: number): string {
  return Array.from(crypto.getRandomValues(new Uint8Array(bytes)), (b) => b.toString(16).padStart(2, '0')).join('');
}

// הפנייה לשרת בכל האפליקציה, חוץ מ-openStream. גוף התשובה נקרא בתוך מגבלת הזמן, כי
// ברשת חלשה החיבור יכול להיתקע גם אחרי שהכותרות כבר הגיעו
export async function send(path: string, options: SendOptions = {}): Promise<RawResponse> {
  const { method = 'GET', body, tenantId, timeoutMs = DEFAULT_TIMEOUT_MS } = options;
  const controller = new AbortController();
  // הדפדפן קובע את המזהה ולא השרת, כדי שיהיה ידוע גם כשלא חזרה תשובה
  const traceId = randomHex(16);
  const timeoutId = setTimeout(() => controller.abort(), timeoutMs);

  try {
    const res = await fetch(`${API_BASE_URL}/api/${path}`, {
      method,
      headers: tenantHeaders({
        Accept: 'application/json',
        // תקן W3C - השרת ו-Application Insights ממשיכים את המזהה הזה לבד
        traceparent: `00-${traceId}-${randomHex(8)}-01`,
        ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
      }, tenantId),
      body: body === undefined ? undefined : JSON.stringify(body),
      signal: controller.signal,
    });
    const text = res.status === 204 ? '' : await res.text();
    return { status: res.status, ok: res.ok, data: parseJson(text), traceId };
  } catch {
    throw new ApiConnectivityError(controller.signal.aborted ? TIMEOUT_ERROR_MESSAGE : NETWORK_ERROR_MESSAGE, traceId);
  } finally {
    clearTimeout(timeoutId);
  }
}

function parseJson(text: string): any {
  if (!text) return null;
  try {
    return JSON.parse(text);
  } catch {
    return null;
  }
}

// תשובה שנקראת תוך כדי הגעה, למדידת מהירות. ניתוק נזרק כמו שהוא
export async function openStream(path: string, failureMessage: string, signal: AbortSignal): Promise<Response> {
  const res = await fetch(`${API_BASE_URL}/api/${path}`, { headers: tenantHeaders({}), cache: 'no-store', signal });
  if (!res.ok) {
    throwIfSessionExpired(res.status);
    throw new ApiResponseError(`${failureMessage} (${res.status})`, res.status, `GET /api/${path.split('?')[0]}`, '');
  }
  return res;
}

interface RequestOptions extends SendOptions {
  // סטטוסים שפירושם "אין נתונים" ולא תקלה - הקריאה מחזירה עבורם null
  emptyOn?: number[];
}

// קריאה של משתמש מחובר: 401 מנתק למסך ההתחברות, וכל שגיאה אחרת נזרקת עם
// ההסבר מהשרת, או עם failureMessage כשאין הסבר
export async function request<T>(path: string, failureMessage: string, options: RequestOptions = {}): Promise<T> {
  const { emptyOn, ...sendOptions } = options;
  const { status, ok, data, traceId } = await send(path, sendOptions);

  if (emptyOn?.includes(status)) return null as T;
  if (!ok) {
    throwIfSessionExpired(status);
    const isRead = (sendOptions.method ?? 'GET') === 'GET';
    const explanation = isRead ? null : data?.message || data?.detail;
    throw new ApiResponseError(
      explanation || `${failureMessage} (${status})`,
      status,
      `${sendOptions.method ?? 'GET'} /api/${path.split('?')[0]}`,
      traceId,
    );
  }
  return data as T;
}
