import React from 'react';
import { AI_THREAT_MAPPING, type ThreatStatus } from '../data/aiThreatMapping';
import { colors, radius, spacing } from '../styles/theme';
import { Card } from './ui/Card';

const STATUS_STYLE: Record<ThreatStatus, { bg: string; fg: string }> = {
  critical: { bg: colors.dangerBg, fg: colors.dangerSoft },
  gap: { bg: colors.warningBg, fg: colors.warningSoft },
  partial: { bg: 'rgba(124,58,237,0.16)', fg: '#c4b5fd' },
  ok: { bg: colors.successBg, fg: colors.successSoft },
  na: { bg: colors.card, fg: colors.textFaint },
};

// גרסה מפושטת-לתצוגה של docs/security/ai-threat-mapping.md - 10 הקטגוריות
// של OWASP Top 10 for LLM Applications מול הקוד שלנו, כטבלה סרוקה-בקלות
// (באדג' + משפט אחד) ולא פסקאות מלאות. המקור המלא (נימוקים, הנחות,
// עומק-בדיקה אמפירי/תיאורטי) נשאר בקובץ ה-Markdown בריפו
export const AiThreatMappingTable: React.FC = () => (
  <Card padded={false} style={{ overflow: 'hidden' }}>
    <div
      style={{
        background: 'linear-gradient(135deg, rgba(239,68,68,0.14), rgba(124,58,237,0.1))',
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
          color: colors.dangerSoft,
          marginBottom: '4px',
        }}
      >
        🛡️ מיפוי איומי-AI
      </div>
      <div style={{ fontSize: '15px', fontWeight: 800, color: colors.textPrimary }}>
        OWASP Top 10 for LLM Applications - מול הקוד שלנו בפועל
      </div>
    </div>

    <div style={{ padding: spacing.lg }}>
      <div
        style={{
          fontSize: '12.5px',
          color: colors.textSecondary,
          lineHeight: 1.7,
          background: colors.surface,
          border: `1px solid ${colors.borderSubtle}`,
          borderRadius: radius.md,
          padding: '10px 14px',
          marginBottom: spacing.lg,
        }}
      >
        <b style={{ color: colors.textPrimary }}>עקרון-העל:</b> לא כל קטגוריה מקבלת אותו משקל - עדיפות =
        חשיפה-לקלט-לא-מהימן × נזק-פוטנציאלי. קטגוריה "לא רלוונטי" נרשמת במפורש עם ההנחה שמאחוריה, לא מושמטת.
        המיפוי נבדק מחדש בכל הוספת-יכולת לסוכן (tool/מקור-נתונים חדש) - קטגוריה שהייתה שולית יכולה "לעלות דרגה".
      </div>

      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'separate', borderSpacing: '0 6px', fontSize: '13px' }}>
          <thead>
            <tr>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>קטגוריה</th>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>סטטוס</th>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>הסבר</th>
            </tr>
          </thead>
          <tbody>
            {AI_THREAT_MAPPING.map((row) => {
              const { bg, fg } = STATUS_STYLE[row.status];
              return (
                <tr key={row.code} style={{ background: colors.surface }}>
                  <td style={{ padding: '10px', whiteSpace: 'nowrap', borderStartStartRadius: radius.sm, borderEndStartRadius: radius.sm }}>
                    <div style={{ fontSize: '11px', color: colors.textFaint, fontFamily: 'monospace' }}>{row.code}</div>
                    <div style={{ fontWeight: 700, color: colors.textPrimary }}>{row.category}</div>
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
                    <div style={{ marginTop: '8px', fontSize: '12px' }}>
                      <span style={{ fontWeight: 700, color: colors.accentSoft }}>איפה בקוד / בענן:</span>
                      <ul style={{ margin: '4px 0 0', paddingInlineStart: '18px' }}>
                        {row.whereInCode.map((loc, j) => (
                          <li key={j}>
                            <code style={{ fontSize: '11.5px', color: colors.textPrimary }}>{loc}</code>
                          </li>
                        ))}
                      </ul>
                      {row.codeSnippet && (
                        <pre
                          dir="ltr"
                          style={{
                            margin: '8px 0 0',
                            padding: '10px 12px',
                            background: 'rgba(0,0,0,0.35)',
                            border: `1px solid ${colors.border}`,
                            borderRadius: radius.sm,
                            fontSize: '11.5px',
                            lineHeight: 1.5,
                            color: colors.textPrimary,
                            overflowX: 'auto',
                            textAlign: 'left',
                          }}
                        >
                          <code>{row.codeSnippet}</code>
                        </pre>
                      )}
                    </div>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      <div style={{ fontSize: '11px', color: colors.textFaint, marginTop: spacing.md }}>
        מיפוי מלא עם נימוקים, הנחות ועומק-בדיקה (אמפירי/תיאורטי/לא-נבדק) לכל קטגוריה:{' '}
        <code style={{ fontSize: '11px' }}>docs/security/ai-threat-mapping.md</code>
      </div>
    </div>
  </Card>
);

export default AiThreatMappingTable;
