import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { ApiResponseError } from '../api/apiClient';
import { telemetryService } from '../api/telemetryService';
import { measureDownload, measureUpload } from './measureSpeed';

// שרת שמוסר חלק של 100KB בכל intervalMs, עד totalChunks ואז נתקע
function serve({ intervalMs, totalChunks = Infinity }: { intervalMs: number; totalChunks?: number }) {
  vi.spyOn(telemetryService, 'downloadTest').mockImplementation(async (_kb, signal) => {
    let sent = 0;
    const read = () => new Promise((resolve, reject) => {
      signal.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError')));
      if (sent++ < totalChunks) setTimeout(() => resolve({ done: false, value: new Uint8Array(100_000) }), intervalMs);
    });
    return { body: { getReader: () => ({ read }) } } as unknown as Response;
  });
}

async function finish<T>(run: Promise<T>): Promise<T> {
  await vi.advanceTimersByTimeAsync(120_000);
  return run;
}

beforeEach(() => { vi.useFakeTimers(); });
afterEach(() => { vi.useRealTimers(); vi.restoreAllMocks(); });

it('reports a slow connection as slow, not as disconnected', async () => {
  serve({ intervalMs: 800 }); // 1Mbps, קובץ של 5MB היה לוקח 42 שניות

  const result = await finish(measureDownload());

  expect(result.successCount).toBe(3);
  expect(result.mbps).toBeCloseTo(1, 0);
});

it('reports a download that stops in the middle as a disconnection', async () => {
  serve({ intervalMs: 100, totalChunks: 5 });

  expect((await finish(measureDownload())).successCount).toBe(0);
});

it('sends small uploads on a slow connection and larger ones on a fast one', async () => {
  let mbps = 1;
  const upload = vi.spyOn(telemetryService, 'uploadTest').mockImplementation(
    (content) => new Promise((resolve) => setTimeout(resolve, (content.length * 8) / (mbps * 1000))));

  expect((await finish(measureUpload())).mbps).toBeCloseTo(1, 1);
  expect(upload.mock.lastCall![0].length).toBe(128 * 1024);

  mbps = 50;
  expect((await finish(measureUpload())).mbps).toBeCloseTo(50, 0);
  expect(upload.mock.lastCall![0].length).toBe(2 * 1024 * 1024);
});

it('does not call it a disconnection when the server refuses the test', async () => {
  const tooMany = new ApiResponseError('x', 429, 'POST', 't');
  vi.spyOn(telemetryService, 'uploadTest').mockRejectedValue(tooMany);
  vi.spyOn(telemetryService, 'downloadTest').mockRejectedValue(tooMany);

  await expect(measureUpload()).rejects.toThrow('נסו שוב בעוד דקה');
  await expect(measureDownload()).rejects.toThrow('נסו שוב בעוד דקה');
});

// מהירות אחרת לכל ניסיון. ההעלאה בודקת קודם שני גדלים, ולכן שתי הראשונות לא נספרות
function uploadSpeeds(...speeds: number[]) {
  let call = 0;
  return vi.spyOn(telemetryService, 'uploadTest').mockImplementation((content) => {
    const mbps = call < 2 ? 90 : speeds[call - 2];
    call++;
    return new Promise((resolve) => setTimeout(resolve, (content.length * 8) / (mbps * 1000)));
  });
}

it('ignores a single slow moment, and measures more before deciding', async () => {
  uploadSpeeds(90, 20, 88, 91, 89);
  const result = await finish(measureUpload());
  expect(result).toMatchObject({ totalAttempts: 5, unstable: false });
  expect(result.mbps).toBeGreaterThan(85);
});

it('reports a connection that keeps slowing down as unstable', async () => {
  uploadSpeeds(90, 20, 88, 25, 89);
  expect(await finish(measureUpload())).toMatchObject({ totalAttempts: 5, unstable: true });
});

it('stops after three attempts on a steady connection', async () => {
  uploadSpeeds(90, 80, 85);
  expect(await finish(measureUpload())).toMatchObject({ totalAttempts: 3, unstable: false });
});
