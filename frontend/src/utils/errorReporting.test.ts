import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { incidentService } from '../api/incidentService';
import { flushPendingReports, reportSilentError } from './errorReporting';

const create = vi.spyOn(incidentService, 'create');
const pending = () => JSON.parse(localStorage.getItem('bugtracker.pendingErrorReports') ?? '[]');

beforeEach(() => {
  localStorage.clear();
  create.mockReset();
});

afterEach(() => localStorage.clear());

describe('reportSilentError', () => {
  it('keeps a crash while the server is down and sends it once when the server is back', async () => {
    create.mockRejectedValue(new Error('offline'));
    expect(await reportSilentError('CLIENT_JS_CRASH', 'boom')).toBe(false);
    expect(pending()).toHaveLength(1);

    create.mockResolvedValue({ message: 'queued' });
    await flushPendingReports();
    await flushPendingReports();

    expect(create).toHaveBeenCalledTimes(2);
    expect(create.mock.lastCall![0]).toMatchObject({ errorCode: 'CLIENT_JS_CRASH', errorMessage: 'boom' });
    expect(pending()).toEqual([]);
  });

  it('saves the report before the server answers, and does not send it twice meanwhile', async () => {
    let answer!: (value: { message: string }) => void;
    create.mockReturnValue(new Promise((resolve) => { answer = resolve; }));

    const result = reportSilentError('CLIENT_JS_CRASH', 'boom');
    await vi.waitFor(() => expect(create).toHaveBeenCalled());
    expect(pending()).toHaveLength(1);
    await flushPendingReports();
    expect(create).toHaveBeenCalledTimes(1);

    answer({ message: 'queued' });
    expect(await result).toBe(true);
    expect(pending()).toEqual([]);
  });
});
