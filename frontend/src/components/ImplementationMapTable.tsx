import React from 'react';
import type { ImplementationLayer, ImplementationRow } from '../data/aiImplementationMap';
import { colors, radius, spacing } from '../styles/theme';
import { Card } from './ui/Card';

const LAYER_STYLE: Record<ImplementationLayer, { bg: string; fg: string }> = {
  Backend: { bg: 'rgba(37,99,235,0.16)', fg: '#93c5fd' },
  Frontend: { bg: 'rgba(124,58,237,0.16)', fg: '#c4b5fd' },
  Tests: { bg: colors.successBg, fg: colors.successSoft },
  'Azure/Cloud': { bg: 'rgba(56,189,248,0.14)', fg: colors.accentSoft },
};

// "מה זה בפועל באתר" - משלים את טבלאות-התיאוריה (AiThreatMappingTable/
// PromptInjectionDefensesTable/ToolSecurityReviewTable) עם מיפוי קונקרטי:
// לכל שורה - קובץ/קומפוננטה/משאב-Azure אמיתי + מה הוא עושה + לאיזה נושא
// הוא קשור. המטרה: לסגור את הפער בין "למדנו תיאוריה" לבין "הנה בדיוק איפה
// זה רץ בבקאנד/פרונט/בענן", באותו פורמט-טבלה עקבי כמו שאר החוברת
interface ImplementationMapTableProps {
  rows: ImplementationRow[];
}

export const ImplementationMapTable: React.FC<ImplementationMapTableProps> = ({ rows }) => (
  <Card padded={false} style={{ overflow: 'hidden' }}>
    <div
      style={{
        background: 'linear-gradient(135deg, rgba(37,99,235,0.14), rgba(56,189,248,0.1))',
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
        🧩 מה זה בפועל באתר
      </div>
      <div style={{ fontSize: '15px', fontWeight: 800, color: colors.textPrimary }}>
        קובץ/קומפוננטה/משאב-Azure אמיתי לכל נושא - לא רק תיאוריה
      </div>
    </div>

    <div style={{ padding: spacing.lg }}>
      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'separate', borderSpacing: '0 6px', fontSize: '13px' }}>
          <thead>
            <tr>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>שכבה</th>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>קובץ / קומפוננטה / משאב</th>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>מה זה עושה בפועל</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row, i) => {
              const { bg, fg } = LAYER_STYLE[row.layer];
              return (
                <tr key={i} style={{ background: colors.surface }}>
                  <td style={{ padding: '10px', whiteSpace: 'nowrap', verticalAlign: 'top', borderStartStartRadius: radius.sm, borderEndStartRadius: radius.sm }}>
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
                      {row.layer}
                    </span>
                  </td>
                  <td style={{ padding: '10px', verticalAlign: 'top', minWidth: '220px' }}>
                    <code style={{ fontSize: '12px', color: colors.textPrimary, lineHeight: 1.6 }}>{row.item}</code>
                  </td>
                  <td style={{ padding: '10px', lineHeight: 1.6, color: colors.textSecondary, borderStartEndRadius: radius.sm, borderEndEndRadius: radius.sm }}>
                    <div style={{ fontSize: '12px', color: colors.textFaint, fontStyle: 'italic', marginBottom: '6px' }}>
                      <span style={{ fontWeight: 700 }}>במילים פשוטות: </span>
                      {row.simpleExplanation}
                    </div>
                    <div>{row.whatItDoes}</div>
                    <div style={{ fontSize: '12px', color: colors.textFaint, fontStyle: 'italic', marginTop: '6px' }}>
                      <span style={{ fontWeight: 700 }}>קשור ל: </span>
                      {row.tiedTo}
                    </div>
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

export default ImplementationMapTable;
