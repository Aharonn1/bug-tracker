import React from 'react';
import { useAzureServiceHealth } from '../hooks/useAzureServiceHealth';
import { colors } from '../styles/theme';
import { Card } from './ui/Card';

// שונה מהותית מ-AzureAppServiceHealthCard/AzureSqlHealthCard - אלה בודקים
// "האם המשאב שלנו מגיב" (מדדים שנגזרים מהמשאב עצמו). זה בודק "האם ל-Azure
// עצמו יש תקלה מוכרזת" (Service Health) - עובדה שמיקרוסופט מפרסמת, לא
// משהו שנגזר. בדיוק ההבדל בין "זה אנחנו" ל"זה אז'ור" כשמאבחנים תקרית
const EVENT_TYPE_LABELS: Record<string, string> = {
  ServiceIssue: 'תקלה',
  PlannedMaintenance: 'תחזוקה מתוכננת',
  HealthAdvisory: 'הודעה',
  SecurityAdvisory: 'הודעת אבטחה',
  EmergingIssues: 'תקלה בבירור',
  RCA: 'סיכום תקלה',
};

// Azure מחזיר באותה רשימה גם תחזוקה והודעות. רק אלה הן תקלות
const isOutage = (eventType: string) => eventType === 'ServiceIssue' || eventType === 'EmergingIssues';

export const AzureServiceHealthCard: React.FC = () => {
  const { health, loading, error, reload } = useAzureServiceHealth();

  return (
    <Card
      title="Azure Service Health - תקלות והודעות של מיקרוסופט"
      action={
        <button
          onClick={() => reload()}
          disabled={loading}
          style={{
            backgroundColor: 'transparent',
            border: `1px solid ${colors.border}`,
            color: colors.textMuted,
            borderRadius: '6px',
            padding: '4px 10px',
            fontSize: '12px',
            cursor: loading ? 'default' : 'pointer',
            opacity: loading ? 0.6 : 1,
          }}
        >
          {loading ? 'טוען...' : 'רענן'}
        </button>
      }
    >
      {error ? (
        <div style={{ color: colors.dangerSoft, fontSize: '13px' }}>
          שגיאה בבדיקת Azure Service Health: {error}
        </div>
      ) : loading && !health ? (
        <div style={{ color: colors.textFaint, fontSize: '13px' }}>טוען...</div>
      ) : !health ? (
        <div style={{ color: colors.textFaint, fontSize: '13px' }}>
          Azure Service Health לא מוגדר כרגע (חסרה הרשאת Reader על ה-subscription, או שהפרטים עדיין לא הוגדרו ב-App Settings).
        </div>
      ) : health.activeEvents.length === 0 ? (
        <div
          style={{
            display: 'flex',
            alignItems: 'center',
            gap: '10px',
            padding: '12px 14px',
            borderRadius: '8px',
            backgroundColor: colors.successBg,
            border: `1px solid ${colors.success}`,
          }}
        >
          <span style={{ fontSize: '16px' }}>✓</span>
          <span style={{ fontSize: '13.5px', color: colors.successSoft }}>
            אין כרגע תקלות או הודעות פעילות של Azure למנוי שלנו
          </span>
        </div>
      ) : (
        <div style={{ display: 'flex', flexDirection: 'column', gap: '10px' }}>
          {health.activeEvents.map((ev, i) => (
            <div
              key={i}
              style={{
                padding: '12px 14px',
                borderRadius: '8px',
                backgroundColor: isOutage(ev.eventType) ? colors.dangerBg : colors.warningBg,
                border: `1px solid ${isOutage(ev.eventType) ? colors.dangerBorder : colors.warning}`,
              }}
            >
              <div style={{ display: 'flex', justifyContent: 'space-between', gap: '10px', flexWrap: 'wrap', marginBottom: '4px' }}>
                <span style={{ fontSize: '14px', fontWeight: 700, color: isOutage(ev.eventType) ? colors.dangerSoft : colors.warningSoft }}>{ev.title}</span>
                <span style={{ fontSize: '11px', color: colors.textFaint }}>{EVENT_TYPE_LABELS[ev.eventType] ?? ev.eventType}</span>
              </div>
              {ev.summary && (
                <div style={{ fontSize: '12.5px', color: colors.textMuted, marginBottom: '6px' }}>{ev.summary}</div>
              )}
              {ev.impactedServices.length > 0 && (
                <div style={{ fontSize: '11.5px', color: colors.textFaint }}>
                  שירותים מושפעים: {ev.impactedServices.join(', ')}
                </div>
              )}
            </div>
          ))}
        </div>
      )}

      <div style={{ fontSize: '11px', color: colors.textFaint, marginTop: '14px', lineHeight: 1.6 }}>
        זה לא מדד שנגזר מהמשאבים שלנו - אלה הודעות רשמיות של מיקרוסופט על המנוי שלנו: תקלות, תחזוקה מתוכננת והמלצות. כשתקרית נחקרת על ידי סוכן ה-RCA, המידע הזה מוזרק אוטומטית לניתוח שלו, כדי שהוא יוכל להבדיל בין "באג אצלנו" לבין "תקלת תשתית של Azure עצמו".
      </div>
    </Card>
  );
};

export default AzureServiceHealthCard;
