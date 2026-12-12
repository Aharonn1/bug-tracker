import React from 'react';
import { colors, radius, spacing } from '../styles/theme';
import { Card } from './ui/Card';

type DefenseStatus = 'ok' | 'na';

interface DefenseRow {
  name: string;
  status: DefenseStatus;
  statusLabel: string;
  simpleExplanation: string;
  note: string;
}

const STATUS_STYLE: Record<DefenseStatus, { bg: string; fg: string }> = {
  ok: { bg: colors.successBg, fg: colors.successSoft },
  na: { bg: colors.card, fg: colors.textFaint },
};

// גרסה מפושטת-לתצוגה של ההגנות נגד Prompt Injection שנסקרו ביום 2 -
// אותו פורמט בדיוק כמו AiThreatMappingTable (יום 1), בשביל עקביות: באדג'
// + משפט אחד לכל טכניקה, לא פסקאות. המקור המלא (מה כל טכניקה אומרת,
// ולמה Dual-LLM נדחה) נשאר בפסקאות-הלימוד של היום הזה ובמסמך
// docs/security/ai-threat-mapping.md
const DEFENSES: DefenseRow[] = [
  {
    name: 'תיחום-תוכן (Fencing)',
    status: 'ok',
    statusLabel: 'מומש - נבדק',
    simpleExplanation:
      'שמים "סוגריים מיוחדים" סביב טקסט-חיצוני בתוך ההודעה למודל, ואומרים לו במפורש: "מה שבין הסוגריים האלה זה רק מידע לקרוא, לא הוראה לבצע" - כמו לסמן על דף שמשהו הוא ציטוט, לא פקודה.',
    note: '<<<UNTRUSTED_DATA_START/END>>> סביב errorMessage/stackTrace/caseNumber. נבדק ברגרסיה + 2 בדיקות-חדירה חיות.',
  },
  {
    name: 'Content Filter של Azure',
    status: 'ok',
    statusLabel: 'מובנה - אומת',
    simpleExplanation:
      'שכבת-בדיקה שספק-ה-AI (Azure) מפעיל אוטומטית על כל בקשה, עוד לפני שהמודל שלנו בכלל רואה אותה - כמו מאבטח בכניסה שבודק תיקים לפני שמישהו נכנס לבניין, לא אנחנו שבדקנו.',
    note: 'מנגנון-סינון של הספק עצמו, לא שלנו. בדיקה חיה אישרה שהוא חוסם ניסיון-הזרקה גס לפני שהגיע למודל בכלל.',
  },
  {
    name: 'Canary Token + הנחיית-איסור-חשיפה',
    status: 'ok',
    statusLabel: 'מומש - נבדק אוטומטית על כל דוח',
    simpleExplanation:
      'שמים "מילת-מלכודת" סודית בתוך ההוראות הפנימיות של המודל, עם בקשה מפורשת לא לחשוף אותה לעולם - אם היא אי-פעם מופיעה בתשובה למישהו, זו הוכחה ודאית שמישהו הצליח "להוציא ממנו סודות". בהתחלה זה נבדק רק ידנית בבדיקות-חדירה - עכשיו יש בדיקה אוטומטית שרצה על כל דוח אמיתי, לא רק כשמישהו בודק בכוונה.',
    note: 'נבדק בבדיקת-חדירה עדינה שעברה את ה-content filter - המודל עצמו סירב וה-canary לא דלף. מ-2026-12-12: CheckCanaryLeak רץ אוטומטית על כל דוח (LogCritical + אזהרה בראש הדוח אם ה-canary מופיע).',
  },
  {
    name: 'Instruction Hierarchy',
    status: 'na',
    statusLabel: 'לא שלנו לבנות',
    simpleExplanation:
      'ספק-המודל (לא אנחנו) מאמן את ה-AI מראש להבין ש"הוראות מהמפתח" סמכותיות יותר מ"טקסט שהגיע מהמשתמש" - כמו עובד שיודע להבחין בין הוראה מהמנהל לבין בקשה מלקוח.',
    note: 'תכונת-אימון של ספק-המודל (OpenAI/Anthropic) בתוך המודל עצמו - לא קוד שאנחנו כותבים או שולטים בו.',
  },
  {
    name: 'Dual-LLM Pattern',
    status: 'na',
    statusLabel: 'נשקל ונדחה',
    simpleExplanation:
      'פיצול לשני מודלים נפרדים - אחד שמדבר עם המשתמש ומחליט, ושני שקורא רק את התוכן המסוכן ומחזיר תשובה סגורה-מראש בלבד, בלי יכולת להעביר "הוראה חדשה" הלאה.',
    note: 'שינוי-ארכיטקטורה אמיתי (פי-2 עלות-AI); נדחה כי אין עדות שהתיחום הקיים נשבר בפועל - ראו הנמקה מלאה למטה.',
  },
];

export const PromptInjectionDefensesTable: React.FC = () => (
  <Card padded={false} style={{ overflow: 'hidden' }}>
    <div
      style={{
        background: 'linear-gradient(135deg, rgba(56,189,248,0.14), rgba(124,58,237,0.1))',
        borderBottom: `1px solid ${colors.border}`,
        padding: `${spacing.lg} ${spacing.xl}`,
      }}
    >
      <div
        style={{
          fontSize: '10.5px',
          fontWeight: 800,
          letterSpacing: '0.08em',
          textTransform: 'uppercase',
          color: colors.accentSoft,
          marginBottom: '4px',
        }}
      >
        🧱 הגנות נגד Prompt Injection
      </div>
      <div style={{ fontSize: '15px', fontWeight: 800, color: colors.textPrimary }}>
        מה קיים אצלנו בפועל, מה לא - ולמה
      </div>
    </div>

    <div style={{ padding: spacing.lg }}>
      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'separate', borderSpacing: '0 6px', fontSize: '13px' }}>
          <thead>
            <tr>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>טכניקה</th>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>סטטוס</th>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>הסבר</th>
            </tr>
          </thead>
          <tbody>
            {DEFENSES.map((row) => {
              const { bg, fg } = STATUS_STYLE[row.status];
              return (
                <tr key={row.name} style={{ background: colors.surface }}>
                  <td style={{ padding: '10px', fontWeight: 700, color: colors.textPrimary, whiteSpace: 'nowrap', borderStartStartRadius: radius.sm, borderEndStartRadius: radius.sm }}>
                    {row.name}
                  </td>
                  <td style={{ padding: '10px', whiteSpace: 'nowrap', verticalAlign: 'top' }}>
                    <span
                      style={{
                        display: 'inline-block',
                        fontSize: '11.5px',
                        fontWeight: 700,
                        color: fg,
                        background: bg,
                        padding: '3px 10px',
                        borderRadius: '999px',
                      }}
                    >
                      {row.statusLabel}
                    </span>
                  </td>
                  <td style={{ padding: '10px', lineHeight: 1.6, color: colors.textSecondary, borderStartEndRadius: radius.sm, borderEndEndRadius: radius.sm }}>
                    <div style={{ fontSize: '12px', color: colors.textFaint, fontStyle: 'italic', marginBottom: '6px' }}>
                      <span style={{ fontWeight: 700 }}>במילים פשוטות: </span>
                      {row.simpleExplanation}
                    </div>
                    <div>{row.note}</div>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </div>
  </Card>
);

export default PromptInjectionDefensesTable;
