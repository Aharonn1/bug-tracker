import { expect, it } from 'vitest';
import { byHourOfDay, describePattern } from './internetHistory';

// שעה מקומית, כדי שהבדיקה לא תהיה תלויה באזור הזמן של המחשב
const at = (day: number, hour: number, clientProblems: number, serverProblems = 0) =>
  ({ hour: new Date(2026, 11, day, hour).toISOString(), checks: 5, clientProblems, serverProblems });
const describe = (...hours: ReturnType<typeof at>[]) => describePattern(byHourOfDay({ hours }));

it('finds a problem that comes back at the same hour', () => {
  expect(describe(at(1, 10, 3), at(2, 10, 2), at(3, 10, 4), at(4, 10, 0), at(1, 14, 1)))
    .toBe('בעיה שחוזרת סביב 10:00: ב-3 מתוך 4 ימים שנבדקו בשעה הזו.');
});

it('does not call one bad day a pattern', () => {
  expect(describe(at(1, 10, 5), at(2, 10, 0))).toContain('לא בשעה קבועה');
});

it('does not blame the office internet when our server was slow', () => {
  expect(describe(at(1, 10, 0, 5), at(2, 10, 0, 5), at(3, 10, 0, 5))).toContain('לא נמצאו בעיות');
});
