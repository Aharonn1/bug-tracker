import React from 'react';
import { SectionHeader } from '../components/ui/SectionHeader';
import { ClaudeCodeUpdatesCard } from '../components/ClaudeCodeUpdatesCard';
import { ClaudeCodeUpdatesHistoryTable } from '../components/ClaudeCodeUpdatesHistoryTable';
import { AiEngineeringScheduleCard } from '../components/AiEngineeringScheduleCard';
import { AiThreatMappingTable } from '../components/AiThreatMappingTable';

// עמוד SiteAdmin-בלבד - "חוברת מהנדס AI": גם עדכוני כלי-הפיתוח (Claude Code)
// שהצוות עובד איתו (נבדק אוטומטית פעם ביום מול הדף הרשמי של אנתרופיק), וגם
// תוכנית-הלימוד בת 16 הימים/4 השבועות להעמקה בהנדסת-AI על המערכת הזו עצמה
export const AiEngineeringUpdatesPage: React.FC = () => (
  <section>
    <SectionHeader
      title="חוברת מהנדס AI"
      subtitle="עדכוני Claude Code שהצוות עובד איתו (נבדק אוטומטית פעם ביום) + תוכנית-לימוד 16 ימים להעמקה בהנדסת-AI, מבוססת על המערכת הזו עצמה"
    />

    <div style={{ display: 'flex', flexDirection: 'column', gap: '20px' }}>
      <ClaudeCodeUpdatesCard />
      <ClaudeCodeUpdatesHistoryTable />
      <AiThreatMappingTable />
      <AiEngineeringScheduleCard />
    </div>
  </section>
);

export default AiEngineeringUpdatesPage;
