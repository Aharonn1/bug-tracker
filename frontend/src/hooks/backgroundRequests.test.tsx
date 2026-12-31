import { act, renderHook } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useDbOutageLog } from './useDbOutageLog';
import { useIncidentPushUpdates } from './useIncidentPushUpdates';
import { useNewIncidentsCount } from './useNewIncidentsCount';
import { useOpsSummary } from './useOpsSummary';
import { useTelemetryProbe } from './useTelemetryProbe';
import { API_BASE_URL, AUTH_TOKEN_STORAGE_KEY } from '../config';

const hub = vi.hoisted(() => ({
  start: vi.fn(),
  handlers: {} as Record<string, () => void>,
}));

vi.mock('@microsoft/signalr', () => {
  const connection = {
    on: (_event: string, fn: () => void) => { hub.handlers.newIncident = fn; },
    onreconnecting: (fn: () => void) => { hub.handlers.reconnecting = fn; },
    onreconnected: (fn: () => void) => { hub.handlers.reconnected = fn; },
    onclose: (fn: () => void) => { hub.handlers.close = fn; },
    start: hub.start,
    stop: () => Promise.resolve(),
  };
  class HubConnectionBuilder {
    withUrl() { return this; }
    withAutomaticReconnect() { return this; }
    configureLogging() { return this; }
    build() { return connection; }
  }
  return { HubConnectionBuilder, LogLevel: { Warning: 3 } };
});

const HOUR_MS = 60 * 60 * 1000;
let requests: string[];

const countOf = (path: string) => requests.filter((url) => url.includes(path)).length;
// בצעדים קטנים: act מעדכן את React רק בסופו, אז קפיצה אחת של שעה הייתה
// מדלגת על כל שינוי state שקורה באמצע
const STEP_MS = 1000;
async function advance(ms: number) {
  for (let elapsed = 0; elapsed < ms; elapsed += STEP_MS) {
    await act(() => vi.advanceTimersByTimeAsync(STEP_MS));
  }
}

function wrapper() {
  const client = new QueryClient({ defaultOptions: { queries: { staleTime: 30_000 } } });
  return ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={client}>{children}</QueryClientProvider>
  );
}

beforeEach(() => {
  vi.useFakeTimers();
  requests = [];
  hub.start.mockReset().mockResolvedValue(undefined);
  localStorage.setItem(AUTH_TOKEN_STORAGE_KEY, 'token');
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    requests.push(url);
    return new Response(JSON.stringify(url.includes('db-outage-log') ? [] : { newCount: 0 }));
  }));
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
  localStorage.clear();
});

describe('background requests of one open tab', () => {
  it('stays within the hourly budget while push is connected', async () => {
    renderHook(() => {
      useNewIncidentsCount(useIncidentPushUpdates());
      useDbOutageLog();
      useOpsSummary();
    }, { wrapper: wrapper() });
    await advance(HOUR_MS);

    expect(countOf('new-count')).toBeLessThanOrEqual(7);
    expect(countOf('db-outage-log')).toBeLessThanOrEqual(21);
    expect(countOf('ops-summary')).toBeLessThanOrEqual(13);
    expect(countOf('new-count')).toBeGreaterThanOrEqual(5);
    expect(countOf('db-outage-log')).toBeGreaterThanOrEqual(19);
    expect(countOf('ops-summary')).toBeGreaterThanOrEqual(11);
  });

  it('keeps the fast poll when push cannot connect', async () => {
    hub.start.mockRejectedValue(new Error('blocked'));
    renderHook(() => useNewIncidentsCount(useIncidentPushUpdates()), { wrapper: wrapper() });
    await advance(HOUR_MS);

    expect(countOf('new-count')).toBeGreaterThanOrEqual(29);
  });

  it('keeps trying to connect after a failed start, more and more slowly', async () => {
    hub.start.mockRejectedValue(new Error('offline'));
    renderHook(() => useIncidentPushUpdates(), { wrapper: wrapper() });
    await advance(10 * 60 * 1000);
    expect(hub.start.mock.calls.length).toBeGreaterThanOrEqual(8);
    expect(hub.start.mock.calls.length).toBeLessThanOrEqual(25);

    hub.start.mockResolvedValue(undefined);
    await advance(90_000);
    const callsWhenConnected = hub.start.mock.calls.length;
    await advance(5 * 60 * 1000);
    expect(hub.start.mock.calls.length).toBe(callsWhenConnected);
  });

  it('returns to the fast poll when push drops, and catches up on reconnect', async () => {
    renderHook(() => useNewIncidentsCount(useIncidentPushUpdates()), { wrapper: wrapper() });
    await advance(10_000);

    act(() => hub.handlers.reconnecting());
    requests = [];
    await advance(10 * 60 * 1000);
    expect(countOf('new-count')).toBeGreaterThanOrEqual(4);

    requests = [];
    act(() => hub.handlers.reconnected());
    await advance(1000);
    expect(countOf('new-count')).toBe(1);
  });

  it('refreshes at once on a new fault, and joins a burst of faults into one more refresh', async () => {
    renderHook(() => useNewIncidentsCount(useIncidentPushUpdates()), { wrapper: wrapper() });
    await advance(10_000);

    requests = [];
    act(() => { for (let i = 0; i < 50; i++) hub.handlers.newIncident(); });
    await advance(1000);
    expect(countOf('new-count')).toBe(1);

    await advance(10_000);
    expect(countOf('new-count')).toBe(2);
  });
});

it('pings our server 5 times per connection check', async () => {
  const { result } = renderHook(() => useTelemetryProbe());
  await act(async () => {
    const run = result.current.runProbe();
    await vi.advanceTimersByTimeAsync(5000);
    await run;
  });

  expect(requests.filter((url) => url === `${API_BASE_URL}/`)).toHaveLength(5);
  // /health בודק גם את המסד, ומסד איטי היה נראה כמו אינטרנט איטי
  expect(countOf('/health')).toBe(0);
});
