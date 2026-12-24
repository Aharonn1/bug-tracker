import React, { useMemo, useState } from 'react';
import type { IncidentStats } from '../../types/bug.types';
import { Card } from '../ui/Card';
import { TrendAreaChart } from '../charts/TrendAreaChart';
import { InfoButton } from '../ui/InfoButton';
import { MetricInfoModal } from '../ui/MetricInfoModal';
import { METRIC_EXPLANATIONS } from '../../content/metricExplanations';

interface Props {
  daily: IncidentStats['daily'];
  selectedDay: string | null;
  onSelectDay: (dayKey: string | null) => void;
}

const TREND_DAYS = 14;

// day הוא YYYY-MM-DD לפי UTC - התצוגה באותו אזור זמן, אחרת התאריך היה זז ביום
export function formatDay(day: string) {
  return new Date(day).toLocaleDateString('he-IL', { day: '2-digit', month: '2-digit', timeZone: 'UTC' });
}

// כרטיס מגמת תקריות בלבד. לחיצה על
// נקודה בוחרת את היום (ה-state עצמו מנוהל ב-IncidentsPage)
export const IncidentTrendCard: React.FC<Props> = ({ daily, selectedDay, onSelectDay }) => {
  const [infoOpen, setInfoOpen] = useState(false);

  const trendData = useMemo(
    () => daily.map(({ day, count }) => ({ label: formatDay(day), day, value: count })),
    [daily]
  );

  const selectedLabel = useMemo(
    () => trendData.find((d) => d.day === selectedDay)?.label ?? null,
    [trendData, selectedDay]
  );

  const handlePointClick = (label: string) => {
    const point = trendData.find((d) => d.label === label);
    if (!point) return;
    onSelectDay(selectedDay === point.day ? null : point.day);
  };

  return (
    <Card title={`מגמת תקריות - ${TREND_DAYS} ימים אחרונים`} action={<InfoButton onClick={() => setInfoOpen(true)} />}>
      <TrendAreaChart data={trendData} selectedLabel={selectedLabel} onPointClick={handlePointClick} />
      {infoOpen && (
        <MetricInfoModal
          title={`מגמת תקריות - ${TREND_DAYS} ימים אחרונים`}
          source={METRIC_EXPLANATIONS.trend.source}
          body={METRIC_EXPLANATIONS.trend.body}
          onClose={() => setInfoOpen(false)}
        />
      )}
    </Card>
  );
};

export default IncidentTrendCard;
