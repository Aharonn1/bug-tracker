import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { loadWithRetry, PageLoadError } from './lazyPage';

let online = true;
beforeEach(() => {
  online = true;
  vi.useFakeTimers();
  vi.spyOn(navigator, 'onLine', 'get').mockImplementation(() => online);
});
afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

it('waits for the connection to return, then loads the page', async () => {
  online = false;
  const load = vi.fn(async () => 'page');
  const result = loadWithRetry(load);
  await vi.advanceTimersByTimeAsync(10 * 60 * 1000);
  expect(load).not.toHaveBeenCalled();

  online = true;
  window.dispatchEvent(new Event('online'));
  await expect(result).resolves.toBe('page');
});

it('recovers from a brief failure', async () => {
  const load = vi.fn().mockRejectedValueOnce(new Error('dropped')).mockResolvedValue('page');
  const result = loadWithRetry(load);
  await vi.advanceTimersByTimeAsync(1000);
  await expect(result).resolves.toBe('page');
});

it('stops after three attempts when the file is gone', async () => {
  const load = vi.fn().mockRejectedValue(new Error('404'));
  const result = expect(loadWithRetry(load)).rejects.toBeInstanceOf(PageLoadError);
  await vi.advanceTimersByTimeAsync(10_000);
  await result;
  expect(load).toHaveBeenCalledTimes(3);
});
