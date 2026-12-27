import { describe, expect, it } from 'vitest';
import { toCountChartData, toDailyCounts, toMetricChartData } from './metricChartData';

describe('metricChartData', () => {
  const points = [
    { timestamp: '2026-12-27T15:00:00Z', value: 40 },
    { timestamp: '2026-12-27T15:05:00Z', value: null },
  ];

  it('drops samples Azure did not measure, but counts them as zero events', () => {
    expect(toMetricChartData(points).map((p) => p.value)).toEqual([40]);
    expect(toCountChartData(points).map((p) => p.value)).toEqual([40, 0]);
  });

  it('fills days without alerts, up to today in the current month', () => {
    const days = [{ day: 2, count: 3 }];

    expect(toDailyCounts(days, 2026, 12, new Date('2026-12-04T10:00:00Z')).map((d) => d.value)).toEqual([0, 3, 0, 0]);
    expect(toDailyCounts(days, 2026, 11, new Date('2026-12-04T10:00:00Z'))).toHaveLength(30);
  });
});
