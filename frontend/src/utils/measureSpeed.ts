// בדיקת מהירות ויציבות אמיתית - שונה מהותית מה-ping ב-useTelemetryProbe, שמודד רק
// זמן תגובה. שני הכיוונים נמדדים מול אותו שרת שלנו, כדי שאפשר יהיה להשוות ביניהם
import { ApiResponseError } from '../api/apiClient';
import { telemetryService } from '../api/telemetryService';

const DOWNLOAD_KB = 5 * 1024;
// קובץ קטן למעקב החי, שרץ כל כמה שניות עד חצי שעה: 5MB בקצב הזה היו מאות MB
const MONITOR_KB = 200;

// כמה ניסיונות נפרדים ברצף, כי הורדה של תיק גדול יכולה להימשך שעות: כך רואים גם
// ניתוקים וגם אם המהירות קופצת. לא במקביל, כי זה היה מנפח את המהירות
const ATTEMPTS = 5;

// בחיבור איטי עוצרים כאן ומחשבים מהירות לפי מה שכבר ירד. המתנה לקובץ השלם הייתה
// מציגה כל חיבור מתחת ל-2.8Mbps כמנותק
const DOWNLOAD_TIME_LIMIT_MS = 8_000;
// כל כך הרבה זמן בלי שהגיע בייט אחד זה ניתוק, לא איטיות
const STALL_MS = 3_000;

const UPLOAD_SIZES = [128 * 1024, 512 * 1024, 2 * 1024 * 1024];
// חלק שעולה מהר יותר מזה קטן מדי למדידה: רוב הזמן הוא ההמתנה לתשובה
const UPLOAD_LONG_ENOUGH_MS = 1_000;
const UPLOAD_TIMEOUT_MS = 15_000;

export interface SpeedResult {
  successCount: number;
  totalAttempts: number;
  // רק מהניסיונות שהצליחו - null אם אף ניסיון לא הצליח
  avgMbps: number | null;
  minMbps: number | null;
  maxMbps: number | null;
}

const toMbps = (bytes: number, ms: number) => (bytes * 8) / (ms / 1000) / 1_000_000;

// השרת ענה, אז זה לא ניתוק
const refused = (error: ApiResponseError) =>
  error.status === 429 ? new Error('בוצעו הרבה בדיקות מהמשרד בדקה האחרונה. נסו שוב בעוד דקה.') : error;

// null = ניתוק
async function downloadOnce(kb: number): Promise<number | null> {
  const controller = new AbortController();
  const timeoutId = setTimeout(() => controller.abort(), DOWNLOAD_TIME_LIMIT_MS);
  let start = performance.now();
  let received = 0;
  let lastByteAt = start;

  try {
    const res = await telemetryService.downloadTest(kb, controller.signal);
    if (!res.body) return null;

    // מכאן הנתונים זורמים. ההמתנה לתשובה היא זמן תגובה, לא מהירות
    start = lastByteAt = performance.now();
    const reader = res.body.getReader();
    while (true) {
      const { done, value } = await reader.read();
      if (done) return toMbps(received, performance.now() - start);
      received += value.byteLength;
      lastByteAt = performance.now();
    }
  } catch (error) {
    if (error instanceof ApiResponseError) throw refused(error);
    const now = performance.now();
    const justSlow = controller.signal.aborted && received > 0 && now - lastByteAt < STALL_MS;
    return justSlow ? toMbps(received, now - start) : null;
  } finally {
    clearTimeout(timeoutId);
  }
}

export const monitorDownloadOnce = () => downloadOnce(MONITOR_KB);

// טקסט ולא בייטים, כי השרת דוחה כל גוף בקשה שאינו JSON
function randomText(length: number): string {
  let text = '';
  while (text.length < length) {
    text += btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(24 * 1024))));
  }
  return text.slice(0, length);
}

async function uploadOnce(content: string): Promise<number | null> {
  const start = performance.now();
  try {
    await telemetryService.uploadTest(content, UPLOAD_TIMEOUT_MS);
    return performance.now() - start;
  } catch (error) {
    if (error instanceof ApiResponseError) throw refused(error);
    return null;
  }
}

function summarize(speeds: (number | null)[]): SpeedResult {
  const ok = speeds.filter((s): s is number => s !== null);
  return {
    successCount: ok.length,
    totalAttempts: speeds.length,
    avgMbps: ok.length ? ok.reduce((sum, s) => sum + s, 0) / ok.length : null,
    minMbps: ok.length ? Math.min(...ok) : null,
    maxMbps: ok.length ? Math.max(...ok) : null,
  };
}

export async function measureDownload(): Promise<SpeedResult> {
  const speeds: (number | null)[] = [];
  for (let i = 0; i < ATTEMPTS; i++) speeds.push(await downloadOnce(DOWNLOAD_KB));
  return summarize(speeds);
}

// מתחילים בחלק קטן ומגדילים רק אם הוא עלה מהר, כדי שחיבור איטי לא יחכה דקות
export async function measureUpload(): Promise<SpeedResult> {
  let size = UPLOAD_SIZES[0];
  for (const nextSize of UPLOAD_SIZES.slice(1)) {
    const ms = await uploadOnce(randomText(size));
    if (ms === null || ms > UPLOAD_LONG_ENOUGH_MS) break;
    size = nextSize;
  }

  const content = randomText(size);
  const speeds: (number | null)[] = [];
  for (let i = 0; i < ATTEMPTS; i++) {
    const ms = await uploadOnce(content);
    speeds.push(ms === null ? null : toMbps(size, ms));
  }
  return summarize(speeds);
}

// הממוצע מסתיר קפיצות: 10, 10, 10, 10, 2 נראה כמו חיבור טוב
export const isUnstable = ({ avgMbps, minMbps }: SpeedResult) =>
  avgMbps !== null && minMbps !== null && minMbps < avgMbps / 2;

// הערכת זמן העברה לקבצים גדולים לפי המהירות שנמדדה - עונה ישירות על "קובץ
// של 3GB ייקח לי כמה זמן בערך", בלי להוריד בפועל 3GB בתוך הבדיקה עצמה
export function estimateTransferTimeMs(fileSizeBytes: number, mbps: number): number {
  const megabits = (fileSizeBytes * 8) / 1_000_000;
  return (megabits / mbps) * 1000;
}

export function formatDuration(ms: number): string {
  const totalSeconds = Math.round(ms / 1000);
  const hours = Math.floor(totalSeconds / 3600);
  const minutes = Math.floor((totalSeconds % 3600) / 60);
  const seconds = totalSeconds % 60;

  if (hours > 0) return `${hours} שעות ו-${minutes} דקות`;
  if (minutes > 0) return `${minutes} דקות ו-${seconds} שניות`;
  return `${seconds} שניות`;
}
