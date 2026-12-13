import React from 'react';
import { EVAL_KIND_LABEL, EVAL_SUITE_PLAN } from '../data/aiEvalSuitePlan';
import type { EvalCheckKind, EvalStatus } from '../data/aiEvalSuitePlan';
import { colors, radius, spacing } from '../styles/theme';
import { Card } from './ui/Card';

const KIND_STYLE: Record<EvalCheckKind, { bg: string; fg: string }> = {
  deterministic: { bg: 'rgba(37,99,235,0.16)', fg: '#93c5fd' },
  judge: { bg: 'rgba(124,58,237,0.16)', fg: '#c4b5fd' },
  refusal: { bg: colors.warningBg, fg: colors.warningSoft },
};

const STATUS_STYLE: Record<EvalStatus, { bg: string; fg: string }> = {
  online: { bg: colors.successBg, fg: colors.successSoft },
  'prompt-only': { bg: colors.warningBg, fg: colors.warningSoft },
  planned: { bg: colors.card, fg: colors.textFaint },
};

const pill = (bg: string, fg: string): React.CSSProperties => ({
  display: 'inline-block',
  fontSize: '11px',
  fontWeight: 700,
  color: fg,
  background: bg,
  padding: '2px 9px',
  borderRadius: '999px',
  margin: '0 0 4px 4px',
});

// התוצר של שבוע 2 יום 1: תכנון ה-Eval Suite מול הכללים האמיתיים שכתובים
// היום ב-system prompt של RcaAgentService - לכל כלל, איפה הוא בקוד, איזה
// סוג-בדיקה הוא דורש, ומה כבר נבדק. אותו פורמט כמו שאר טבלאות-החוברת
export const EvalSuitePlanTable: React.FC = () => (
  <Card padded={false} style={{ overflow: 'hidden' }}>
    <div
      style={{
        background: 'linear-gradient(135deg, rgba(124,58,237,0.14), rgba(245,158,11,0.08))',
        borderBottom: `1px solid ${colors.border}`,
        padding: `${spacing.lg} ${spacing.xl}`,
      }}
    >
      <div
        style={{
          fontSize: '10.5px',
          fontWeight: 800,
          letterSpacing: '0.08em',
          color: colors.violet,
          marginBottom: '4px',
        }}
      >
        🧪 תכנון ה-Eval Suite
      </div>
      <div style={{ fontSize: '15px', fontWeight: 800, color: colors.textPrimary }}>
        כל כלל שכתוב בפרומפט של ה-RCA agent - ואיך נבדוק שהוא באמת מתקיים
      </div>
    </div>

    <div style={{ padding: spacing.lg }}>
      <div
        style={{
          fontSize: '12.5px',
          lineHeight: 1.7,
          color: colors.textSecondary,
          background: colors.surface,
          borderRadius: radius.sm,
          padding: '10px 12px',
          marginBottom: spacing.md,
        }}
      >
        <b style={{ color: colors.textPrimary }}>התמונה בשורה אחת:</b> מתוך 10 כללים, 2 כבר נבדקים אוטומטית על
        כל דוח אמיתי (קישור-הקוד ו-canary) - וזה בעצם <b>online eval דטרמיניסטי</b> שכבר קיים. 4 כללים
        נוספים ניתנים לבדיקה באותה שיטה זולה (חיפוש-מחרוזת), ורק השאר באמת צריכים LLM-as-judge. 3 מהכללים הם
        מקרים שבהם <b>התשובה הנכונה היא לא לענות</b> (לא להציע תיקון) - בדיוק השאלה השלישית של הסניור.
        ודבר שחייבים לזכור בבנייה: <code>temperature = 0.1</code> (RcaAgentService.cs:472) ו-cache לפי מצב-תקרית
        (שורה 91) - eval חייב לעקוף את ה-cache, אחרת הוא בודק תשובה שמורה ולא את הפרומפט החדש.
      </div>

      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'separate', borderSpacing: '0 6px', fontSize: '13px' }}>
          <thead>
            <tr>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>כלל בפרומפט</th>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>סוג בדיקה</th>
              <th style={{ textAlign: 'right', padding: '0 10px 6px', fontSize: '11px', color: colors.textFaint, fontWeight: 700 }}>הסבר ואיך בודקים</th>
            </tr>
          </thead>
          <tbody>
            {EVAL_SUITE_PLAN.map((row) => {
              const status = STATUS_STYLE[row.status];
              return (
                <tr key={row.rule} style={{ background: colors.surface }}>
                  <td style={{ padding: '10px', verticalAlign: 'top', minWidth: '200px', borderStartStartRadius: radius.sm, borderEndStartRadius: radius.sm }}>
                    <div style={{ fontWeight: 700, color: colors.textPrimary, marginBottom: '6px' }}>{row.rule}</div>
                    <code style={{ fontSize: '11.5px', color: colors.textFaint }}>{row.whereInCode}</code>
                  </td>
                  <td style={{ padding: '10px', verticalAlign: 'top', whiteSpace: 'nowrap' }}>
                    {row.kinds.map((k) => (
                      <div key={k}>
                        <span style={pill(KIND_STYLE[k].bg, KIND_STYLE[k].fg)}>{EVAL_KIND_LABEL[k]}</span>
                      </div>
                    ))}
                  </td>
                  <td style={{ padding: '10px', lineHeight: 1.6, color: colors.textSecondary, borderStartEndRadius: radius.sm, borderEndEndRadius: radius.sm }}>
                    <div style={{ fontSize: '12px', color: colors.textFaint, fontStyle: 'italic', marginBottom: '6px' }}>
                      <span style={{ fontWeight: 700 }}>במילים פשוטות: </span>
                      {row.simpleExplanation}
                    </div>
                    <div>{row.howToCheck}</div>
                    <div style={{ marginTop: '6px' }}>
                      <span style={pill(status.bg, status.fg)}>היום: {row.statusLabel}</span>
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

export default EvalSuitePlanTable;
