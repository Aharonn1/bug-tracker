import React from 'react';
import { colors, radius, spacing } from '../styles/theme';
import { Card } from './ui/Card';

type ToolStatus = 'ok' | 'gap';

interface ToolRow {
  name: string;
  status: ToolStatus;
  statusLabel: string;
  simpleExplanation: string;
  note: string;
}

const STATUS_STYLE: Record<ToolStatus, { bg: string; fg: string }> = {
  ok: { bg: colors.successBg, fg: colors.successSoft },
  gap: { bg: colors.card, fg: colors.textFaint },
};

// סקירת-האבטחה בפועל לכל כלי שהסוכן שלנו מפעיל (או עתיד להפעיל) - אותו
// פורמט בדיוק כמו AiThreatMappingTable/PromptInjectionDefensesTable
// (ימים 1-2), בשביל עקביות. זה התוצר הממשי של יום 3: "בטוח כי תוכנן ככה"
// (enum-constrained/מוק) מול "עדיין לא נבנה, ידרוש בדיקה חדשה מאפס"
const TOOLS: ToolRow[] = [
  {
    name: 'check_gateway_latency',
    status: 'ok',
    statusLabel: 'בטוח - secure by design',
    simpleExplanation:
      'הכלי מקבל רק בחירה מתוך רשימה סגורה-מראש (איזה שער ממשלתי) - למודל אין שום אפשרות לבקש לבדוק כתובת-אינטרנט חופשית שהוא בחר בעצמו.',
    note: 'מקבל enum בלבד (TargetGateway), לא URL חופשי. אין יכולת-בחירה אמיתית למודל.',
  },
  {
    name: 'inspect_smartcard_cert',
    status: 'ok',
    statusLabel: 'בטוח - secure by design',
    simpleExplanation:
      'הכלי הזה לא נוגע בשום דבר אמיתי - התשובה שלו "מבוימת" מראש, אז גם אם מישהו "ישכנע" את המודל להפעיל אותו בצורה מוזרה, אין נזק אפשרי.',
    note: 'מוק מלא, לא מבצע שום פעולה אמיתית במערכת.',
  },
  {
    name: 'כלי MCP (list_open_incidents וכו׳)',
    status: 'ok',
    statusLabel: 'בטוח - נבדק בפועל',
    simpleExplanation:
      'כלים חדשים שחושפים מידע-תקריות לעוזר-AI חיצוני של הלקוח - קריאה-בלבד, ונבדק בפועל (לא רק הונח) שלקוח אחד לעולם לא יכול לראות נתונים של לקוח אחר.',
    note: 'תקרת-תוצאות (50) + בידוד-tenant נבדק אמפירית (IncidentMcpToolsTests), לא רק secure-by-design.',
  },
  {
    name: 'search_code / read_file (מתוכנן, שבוע 3)',
    status: 'gap',
    statusLabel: 'טרם נבנה',
    simpleExplanation:
      'כלי עתידי שייתן למודל לבחור בעצמו איזה קובץ לקרוא - זו בדיוק יכולת-הבחירה שהכלים הקיימים לא נותנים לו, ולכן הוא ידרוש בדיקת-אבטחה חדשה לגמרי, לא "הרחבה" של מה שכבר אושר.',
    note: 'יכולת-בחירה אמיתית למודל (לא enum) - התבנית הנוכחית לא נדרשה להתמודד עם זה.',
  },
];

export const ToolSecurityReviewTable: React.FC = () => (
  <Card padded={false} style={{ overflow: 'hidden' }}>
    <div
      style={{
        background: 'linear-gradient(135deg, rgba(167,139,250,0.14), rgba(56,189,248,0.1))',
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
          color: colors.violet,
          marginBottom: '4px',
        }}
      >
        🔧 סקירת-אבטחה לכלי-הסוכן
      </div>
      <div style={{ fontSize: '15px', fontWeight: 800, color: colors.textPrimary }}>
        מה המודל יכול להפעיל, ולמה זה בטוח (או לא עדיין)
      </div>
    </div>

    <div style={{ padding: spacing.lg }}>
      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'separate', borderSpacing: '0 6px', fontSize: '13px' }}>
          <thead>
            <tr>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>כלי</th>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>סטטוס</th>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>הסבר</th>
            </tr>
          </thead>
          <tbody>
            {TOOLS.map((row) => {
              const { bg, fg } = STATUS_STYLE[row.status];
              return (
                <tr key={row.name} style={{ background: colors.surface }}>
                  <td style={{ padding: '10px', fontWeight: 700, color: colors.textPrimary, whiteSpace: 'nowrap', borderStartStartRadius: radius.sm, borderEndStartRadius: radius.sm }}>
                    <code style={{ fontSize: '12px' }}>{row.name}</code>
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

export default ToolSecurityReviewTable;
