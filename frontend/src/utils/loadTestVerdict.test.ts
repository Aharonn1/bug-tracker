import { describe, expect, it } from 'vitest';
import { loadTestVerdict, successRate } from './loadTestVerdict';

const counts = { total: 0, success: 0, blocked: 0, timedOut: 0, otherFailed: 0 };

describe('loadTestVerdict', () => {
  it('does not blame the server when only the address limit rejected requests', () => {
    const run = { ...counts, total: 2235, success: 300, blocked: 1935 };

    expect(successRate(run)).toBe(100);
    const verdict = loadTestVerdict('light', run);
    expect(verdict.ok).toBe(true);
    expect(verdict.lines[0]).toContain('1935 בקשות נחסמו בכוונה');
  });

  it('reports slowness when handled requests time out', () => {
    const run = { ...counts, total: 469, success: 167, blocked: 27, timedOut: 275 };

    expect(successRate(run)).toBeCloseTo(37.8, 1);
    expect(loadTestVerdict('incidents', run).ok).toBe(false);
  });

  it('draws no conclusion when everything was blocked', () => {
    const verdict = loadTestVerdict('light', { ...counts, total: 50, blocked: 50 });

    expect(verdict.ok).toBe(false);
    expect(verdict.lines[1]).toContain('אי אפשר ללמוד');
  });
});
