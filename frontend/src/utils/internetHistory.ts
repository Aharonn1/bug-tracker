import type { OfficeInternetHistoryDto } from '../types/telemetry.types';

export interface HourOfDay {
  hour: number;
  checks: number;
  problems: number;
  days: number;
  problemDays: number;
}

// מקבץ את כל הימים לפי שעה ביום, בשעון של מי שמסתכל. רק בעיות באינטרנט של
// הלקוח: איטיות אצלנו מוצגת בנפרד ולא נזקפת לחובת הספק
export function byHourOfDay({ hours }: Pick<OfficeInternetHistoryDto, 'hours'>): HourOfDay[] {
  const result: HourOfDay[] = Array.from({ length: 24 }, (_, hour) => ({ hour, checks: 0, problems: 0, days: 0, problemDays: 0 }));
  for (const { hour, checks, clientProblems } of hours) {
    const slot = result[new Date(hour).getHours()];
    slot.checks += checks;
    slot.problems += clientProblems;
    slot.days += 1;
    if (clientProblems > 0) slot.problemDays += 1;
  }
  return result;
}

const MIN_PROBLEM_DAYS = 3;
export const hourLabel = (hour: number) => `${String(hour).padStart(2, '0')}:00`;

// משפט אחד על מה שחוזר. בעיה של יום או יומיים היא לא דפוס, ולכן נאמר שהיא לא חוזרת
export function describePattern(hours: HourOfDay[]): string {
  const problems = hours.reduce((sum, h) => sum + h.problems, 0);
  if (problems === 0) return 'לא נמצאו בעיות אינטרנט ב-30 הימים האחרונים.';

  const worst = hours.reduce((a, b) => (b.problemDays > a.problemDays ? b : a));
  return worst.problemDays >= MIN_PROBLEM_DAYS && worst.problemDays * 2 >= worst.days
    ? `בעיה שחוזרת סביב ${hourLabel(worst.hour)}: ב-${worst.problemDays} מתוך ${worst.days} ימים שנבדקו בשעה הזו.`
    : 'היו בעיות, אבל לא בשעה קבועה.';
}
