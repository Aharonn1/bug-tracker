import React from 'react';
import { colors, radius } from '../styles/theme';
import { useSqlHealthMetrics } from '../hooks/useSqlHealthMetrics';
import { describeSqlTier } from '../utils/sqlTier';
import { Card } from './ui/Card';

// סיכום של מה שידוע ומה שלא. בלי תוצאות של הרצות (הן משתנות, ראו 'בדיקת עומס'),
// ורמת מסד הנתונים נקראת מ-Azure כי טקסט קבוע כבר סתר כאן את ההגדרות
const ASSESSED_ON = '27.12.2026';

const Section: React.FC<{ title: string; children: React.ReactNode }> = ({ title, children }) => (
  <div style={{ marginBottom: '14px' }}>
    <div style={{ fontSize: '12px', color: colors.textFaint, fontWeight: 600, marginBottom: '6px' }}>{title}</div>
    <div style={{ fontSize: '13px', color: colors.textSecondary, lineHeight: 1.7 }}>{children}</div>
  </div>
);

export const CapacityFindingsCard: React.FC = () => {
  const { metrics, loading } = useSqlHealthMetrics(24);
  const dtuLimit = metrics?.dtuLimit;

  return (
  <Card
    title="הערכת קיבולת - לעתיד, לא דחוף"
    action={
      <span style={{ fontSize: '11px', color: colors.textFaint }}>עודכן לאחרונה: {ASSESSED_ON}</span>
    }
  >
    <div
      style={{
        padding: '12px 14px',
        marginBottom: '16px',
        backgroundColor: colors.surfaceRaised,
        border: `1px solid ${colors.border}`,
        borderRadius: radius.md,
        color: colors.textSecondary,
        fontSize: '13px',
        lineHeight: 1.7,
      }}
    >
      ℹ️ זה כרגע כלי דמו פנימי, לא production עם מאות משתמשים - <strong>אין דחיפות לפעול לפי מה שכתוב כאן</strong>. זה תיעוד לעתיד, אם היקף השימוש יגדל משמעותית.
    </div>

    <Section title="תשתית נוכחית">
      <strong>App Service:</strong> Basic B1 (ליבת CPU אחת, בלי תמיכה ב-autoscale בכלל - מגבלת tier, לא הגדרה).{' '}
      <strong>SQL Database:</strong> {dtuLimit != null ? describeSqlTier(dtuLimit) : loading ? 'טוען...' : 'לא התקבל מ-Azure כרגע'}.
    </Section>

    <Section title="מה ידוע על עומס">
      עדיין לא ידוע כמה משתמשים אמיתיים האתר מחזיק. "בדיקת עומס" שבהמשך העמוד שולחת הכול מכתובת אחת, והשרת חוסם כתובת ששולחת יותר מ-300 בקשות בדקה. לכן חלק מהכישלונות בה הם הגנה ולא קריסה. שליפת רשימת התקלות כן התגלתה כאיטית כשהרבה בקשות מגיעות יחד.
    </Section>

    <Section title="מסקנה">
      אין סיבה לשדרג לפני בדיקה ממחשבים נפרדים, שתראה אם האיטיות היא בשרת, במסד הנתונים או בשאילתה. כל אחת מהן דורשת פתרון אחר.
    </Section>

    <Section title="מוכנות הקוד">
      <strong>שרת חזק יותר</strong> או מסד נתונים חזק יותר: שינוי הגדרה ב-Azure בלבד, בלי קוד.{' '}
      <strong>כמה שרתים במקביל:</strong> דורש גם שינוי קטן בקוד. העדכונים בזמן אמת, המטמון ומגבלות הקצב נשמרים היום בזיכרון של שרת אחד, ולכן יש לחבר קודם שירות משותף כמו Azure SignalR.
    </Section>
  </Card>
  );
};

export default CapacityFindingsCard;
