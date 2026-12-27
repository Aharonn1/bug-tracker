import type { DailyOccurrenceCountDto, MetricPointDto } from '../types/telemetry.types';

// כולל תאריך ולא רק שעה - טווחי 24 שעות גורמים לנקודה הראשונה והאחרונה
// להיות בימים שונים, ובלי התאריך הן נראות כמעט זהות (רק שעה:דקה)
const label = (p: MetricPointDto) =>
  new Date(p.timestamp).toLocaleString('he-IL', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });

// null פירושו "לא נמדד" ולא 0. ציור שלו כ-0 הראה למשל ימים שעוד לא הגיעו כעומס אפס
export function toMetricChartData(points: MetricPointDto[]) {
  return points.flatMap((p) => (p.value === null ? [] : [{ label: label(p), value: p.value }]));
}

// במדד שסופר אירועים (בקשות, שגיאות), אין ערך = לא קרה כלום
export function toCountChartData(points: MetricPointDto[]) {
  return points.map((p) => ({ label: label(p), value: p.value ?? 0 }));
}

// השרת מחזיר רק ימים שהייתה בהם התרעה. בלי השלמת האפסים, שני ימים רחוקים נראו צמודים
export function toDailyCounts(days: DailyOccurrenceCountDto[], year: number, month: number, now = new Date()) {
  const isCurrentMonth = now.getUTCFullYear() === year && now.getUTCMonth() + 1 === month;
  const lastDay = isCurrentMonth ? now.getUTCDate() : new Date(Date.UTC(year, month, 0)).getUTCDate();
  const countByDay = new Map(days.map((d) => [d.day, d.count]));
  return Array.from({ length: lastDay }, (_, i) => ({ label: String(i + 1), value: countByDay.get(i + 1) ?? 0 }));
}
