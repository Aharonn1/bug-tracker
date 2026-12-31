import { renderHook } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { telemetryService } from '../api/telemetryService';
import { useScheduledInternetReport } from './useScheduledInternetReport';

const speed = { successCount: 3, totalAttempts: 3, mbps: 90, minMbps: 90, maxMbps: 90, unstable: false };
vi.mock('../utils/measureSpeed', () => ({ measureDownload: async () => speed, measureUpload: async () => speed }));
vi.mock('./useTelemetryProbe', () => ({
  EXTERNAL_PING_ATTEMPTS: 3,
  probeConnection: async () => ({ metrics: { latencyMs: 35, pingAttempts: 5, pingFailures: 0, externalLatencyMs: 8 }, report: {}, external: {} }),
}));

beforeEach(() => {
  vi.useFakeTimers();
  vi.spyOn(telemetryService, 'getNetMishpatStatus').mockRejectedValue(new Error('x'));
});
afterEach(() => { vi.useRealTimers(); vi.restoreAllMocks(); });

it('saves a report by itself, only when the server picks this computer', async () => {
  const claim = vi.spyOn(telemetryService, 'claimInternetReport').mockResolvedValueOnce(false).mockResolvedValueOnce(true);
  const save = vi.spyOn(telemetryService, 'saveInternetReport').mockResolvedValue();
  renderHook(() => useScheduledInternetReport(true));

  await vi.advanceTimersByTimeAsync(60_000);
  expect(claim).toHaveBeenCalledTimes(1);
  expect(save).not.toHaveBeenCalled();

  await vi.advanceTimersByTimeAsync(15 * 60_000);
  expect(save).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ automatic: true, verdict: 'האינטרנט שלך תקין', downloadMbps: 90, latencyMs: 35 }));
});

it('does not ask while the internet screen runs its own check', async () => {
  const claim = vi.spyOn(telemetryService, 'claimInternetReport').mockResolvedValue(true);
  renderHook(() => useScheduledInternetReport(false));
  await vi.advanceTimersByTimeAsync(60_000);
  expect(claim).not.toHaveBeenCalled();
});
