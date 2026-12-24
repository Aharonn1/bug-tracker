import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiConnectivityError } from './ApiConnectivityError';
import { NETWORK_ERROR_MESSAGE, TIMEOUT_ERROR_MESSAGE } from './apiClient';
import { authService } from './authService';
import { bugService } from './bugService';
import { incidentService } from './incidentService';
import { SESSION_EXPIRED_EVENT } from './sessionGuard';
import { telemetryService } from './telemetryService';
import { reportHandledApiFailure } from '../utils/errorReporting';

const hangUntilAborted = (_url: string, init: RequestInit) =>
  new Promise<Response>((_, reject) => init.signal!.addEventListener('abort', () => reject(new Error('aborted'))));

const respond = (status: number, body?: unknown) =>
  vi.stubGlobal('fetch', vi.fn(async () => new Response(body === undefined ? null : JSON.stringify(body), { status })));

beforeEach(() => vi.useFakeTimers());
afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('requests on a weak connection', () => {
  it('gives up on a sign-in that gets no answer', async () => {
    vi.stubGlobal('fetch', vi.fn(hangUntilAborted));
    const login = expect(authService.login({ email: 'a', password: 'b' })).rejects.toThrow(TIMEOUT_ERROR_MESSAGE);
    await vi.advanceTimersByTimeAsync(30_000);
    await login;
  });

  it('gives up when the answer stalls after the headers arrived', async () => {
    vi.stubGlobal('fetch', vi.fn(async (_url: string, init: RequestInit) => new Response(new ReadableStream({
      start: (stream) => init.signal!.addEventListener('abort', () => stream.error(new Error('aborted'))),
    }))));
    const load = expect(incidentService.getAll({})).rejects.toThrow(TIMEOUT_ERROR_MESSAGE);
    await vi.advanceTimersByTimeAsync(30_000);
    await load;
  });

  it('lets an AI analysis run longer than an ordinary request', async () => {
    const settled = vi.fn();
    vi.stubGlobal('fetch', vi.fn(hangUntilAborted));
    incidentService.diagnoseWithAgent(1).catch(settled);
    await vi.advanceTimersByTimeAsync(60_000);
    expect(settled).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(120_000);
    expect(settled).toHaveBeenCalled();
  });

  it('explains a dropped connection', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => { throw new TypeError('Failed to fetch'); }));
    await expect(bugService.getAll()).rejects.toThrow(NETWORK_ERROR_MESSAGE);
    await expect(bugService.getAll()).rejects.toBeInstanceOf(ApiConnectivityError);
  });

  it('reports a failed request with the trace id that was sent to the server', async () => {
    const calls: RequestInit[] = [];
    vi.stubGlobal('fetch', vi.fn(async (_url: string, init: RequestInit) => {
      calls.push(init);
      if (calls.length === 1) throw new TypeError('Failed to fetch');
      return new Response('{}');
    }));
    const error = await incidentService.getAll({}).catch((err) => err);
    reportHandledApiFailure(error);
    await vi.advanceTimersByTimeAsync(0);

    const traceparent = (calls[0].headers as Record<string, string>).traceparent;
    expect(traceparent).toMatch(/^00-[0-9a-f]{32}-[0-9a-f]{16}-01$/);
    expect(JSON.parse(calls[1].body as string).traceId).toBe(traceparent.split('-')[1]);
  });

  it('reports a failed request without downloading the source map', async () => {
    respond(500);
    const error = await incidentService.getAll({}).catch((err) => err);
    const fetchMock = vi.fn(async (_url: string, _init: RequestInit) => new Response('{}'));
    vi.stubGlobal('fetch', fetchMock);
    reportHandledApiFailure(error);
    await vi.advanceTimersByTimeAsync(0);

    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(fetchMock.mock.calls[0][0]).toContain('/api/Incidents/ingest');
    expect(fetchMock.mock.calls[0][1].body).toContain('GET /api/Incidents');
  });
});

describe('answers from the server', () => {
  it('signs the user out on 401, but not while signing in', async () => {
    const expired = vi.fn();
    window.addEventListener(SESSION_EXPIRED_EVENT, expired);
    respond(401, { detail: 'סיסמה שגויה' });

    await expect(authService.login({ email: 'a', password: 'b' })).rejects.toThrow('סיסמה שגויה');
    expect(expired).not.toHaveBeenCalled();
    await expect(bugService.getAll()).rejects.toThrow();
    expect(expired).toHaveBeenCalledTimes(1);
    window.removeEventListener(SESSION_EXPIRED_EVENT, expired);
  });

  it('shows the reason for a refused action, and the status when there is none', async () => {
    respond(400, { detail: 'הכותרת ארוכה מדי' });
    await expect(bugService.delete(1)).rejects.toThrow('הכותרת ארוכה מדי');
    respond(400);
    await expect(bugService.delete(1)).rejects.toThrow('כשל במחיקת באג #1 (400)');
  });

  it('treats the listed statuses as no data', async () => {
    respond(403);
    await expect(telemetryService.getSqlHealthMetrics(24)).resolves.toBeNull();
    await expect(telemetryService.getOpsSummary(60)).rejects.toThrow('403');
  });
});
