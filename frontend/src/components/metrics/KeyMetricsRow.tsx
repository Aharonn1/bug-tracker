import React from 'react';
import type { IncidentStats } from '../../types/bug.types';
import { colors } from '../../styles/theme';
import { StatCard } from '../ui/StatCard';
import { METRIC_EXPLANATIONS } from '../../content/metricExplanations';

interface Props {
  // undefined כל עוד הספירה לא הגיעה מהשרת - מציגים "–" ולא 0 מטעה
  stats: IncidentStats | undefined;
}

// שורת מדדי המפתח העליונה - שני מספרים גדולים, בלי חישוב גרפים. כרטיסי
// נט המשפט/ECA הוסרו - הלקוח הנוכחי לא עובד מול המערכות הממשלתיות האלה,
// אז הכרטיסים תמיד הציגו 0 ולא היו רלוונטיים לתצוגה
export const KeyMetricsRow: React.FC<Props> = ({ stats }) => {
  return (
    <div style={{ display: 'flex', gap: '16px', flexWrap: 'wrap' }}>
      <StatCard
        label="אירועים פתוחים לטיפול"
        value={stats?.openCount ?? '–'}
        valueColor={!stats ? colors.textMuted : stats.openCount > 0 ? colors.danger : colors.successSoft}
        explain={METRIC_EXPLANATIONS.totalOpen}
      />
      <StatCard
        label="אירועים קריטיים (Level 4)"
        value={stats?.openCriticalCount ?? '–'}
        valueColor={stats && stats.openCriticalCount > 0 ? colors.danger : colors.textMuted}
        explain={METRIC_EXPLANATIONS.criticalCount}
      />
    </div>
  );
};

export default KeyMetricsRow;
