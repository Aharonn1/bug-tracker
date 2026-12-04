import React from 'react';
import { SectionHeader } from '../components/ui/SectionHeader';
import { ClaudeCodeUpdatesCard } from '../components/ClaudeCodeUpdatesCard';

// עמוד SiteAdmin-בלבד - עדכוני כלי-הפיתוח (Claude Code) שהצוות עובד איתו,
// נבדק אוטומטית פעם ביום מול הדף הרשמי של אנתרופיק
export const AiEngineeringUpdatesPage: React.FC = () => (
  <section>
    <SectionHeader
      title="עדכוני Claude Code"
      subtitle="מה חדש בכלי הפיתוח מבוסס-AI שהצוות עובד איתו - נבדק אוטומטית פעם ביום מול הדף הרשמי של אנתרופיק"
    />

    <div style={{ display: 'flex', flexDirection: 'column', gap: '20px' }}>
      <ClaudeCodeUpdatesCard />
    </div>
  </section>
);

export default AiEngineeringUpdatesPage;
