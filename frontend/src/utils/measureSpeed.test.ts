import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { ApiResponseError } from '../api/apiClient';
import { telemetryService } from '../api/telemetryService';
import { isUnstable, measureDownload, measureUpload } from './measureSpeed';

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

  expect(result.successCount).toBe(5);
  expect(result.avgMbps).toBeCloseTo(1, 0);
});

it('reports a download that stops in the middle as a disconnection', async () => {
  serve({ intervalMs: 100, totalChunks: 5 });

  expect((await finish(measureDownload())).successCount).toBe(0);
});

it('sends small uploads on a slow connection and larger ones on a fast one', async () => {
  let mbps = 1;
  const upload = vi.spyOn(telemetryService, 'uploadTest').mockImplementation(
    (content) => new Promise((resolve) => setTimeout(resolve, (content.length * 8) / (mbps * 1000))));

  expect((await finish(measureUpload())).avgMbps).toBeCloseTo(1, 1);
  expect(upload.mock.lastCall![0].length).toBe(128 * 1024);

  mbps = 50;
  expect((await finish(measureUpload())).avgMbps).toBeCloseTo(50, 0);
  expect(upload.mock.lastCall![0].length).toBe(2 * 1024 * 1024);
});

it('does not call it a disconnection when the server refuses the test', async () => {
  const tooMany = new ApiResponseError('x', 429, 'POST', 't');
  vi.spyOn(telemetryService, 'uploadTest').mockRejectedValue(tooMany);
  vi.spyOn(telemetryService, 'downloadTest').mockRejectedValue(tooMany);

  await expect(measureUpload()).rejects.toThrow('נסו שוב בעוד דקה');
  await expect(measureDownload()).rejects.toThrow('נסו שוב בעוד דקה');
});

it('notices a jumpy connection that the average hides', () => {
  const base = { successCount: 5, totalAttempts: 5, maxMbps: 10 };
  expect(isUnstable({ ...base, avgMbps: 8.4, minMbps: 2 })).toBe(true);
  expect(isUnstable({ ...base, avgMbps: 9, minMbps: 7 })).toBe(false);
});
