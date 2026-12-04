import React from 'react';
import { useClaudeCodeDigestHistory } from '../hooks/useClaudeCodeDigestHistory';
import { colors, radius, spacing } from '../styles/theme';
import { Card } from './ui/Card';

// "יומן" אמיתי: טבלה אחת שמחולקת לשבועות - כל שבוע נפתח בשורת-מפריד
// בולטת (תאריך + מספר-שבוע), ומתחתיה שורה לכל פריט שתועד אז. אותם
// נתונים כמו טבלה שטוחה, רק מאורגנים ככתב-עת ולא כגיליון-אקסל
export const ClaudeCodeUpdatesHistoryTable: React.FC = () => {
  const { digests, isLoading, error } = useClaudeCodeDigestHistory();

  return (
    <Card padded={false} style={{ overflow: 'hidden' }}>
      <div
        style={{
          background: 'linear-gradient(135deg, rgba(124,58,237,0.16), rgba(56,189,248,0.1))',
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
          📖 יומן עדכוני Claude Code
        </div>
        <div style={{ fontSize: '15px', fontWeight: 800, color: colors.textPrimary }}>
          כל התכונות שתועדו, שבוע אחר שבוע
        </div>
      </div>

      <div style={{ padding: spacing.lg }}>
        {error && <div style={{ color: colors.dangerSoft, fontSize: '13px' }}>{error}</div>}
        {!error && isLoading && <div style={{ color: colors.textFaint, fontSize: '13px', padding: spacing.sm }}>טוען...</div>}

        {!error && !isLoading && digests.length === 0 && (
          <div style={{ color: colors.textFaint, fontSize: '13px', padding: spacing.sm }}>
            עוד לא נבדק אף שבוע - לחץ "בדוק עכשיו" בכרטיס שלמעלה.
          </div>
        )}

        {!error && !isLoading && digests.length > 0 && (
          <div style={{ overflowX: 'auto' }}>
            <table style={{ width: '100%', borderCollapse: 'separate', borderSpacing: '0 10px' }}>
              <tbody>
                {digests.map((digest) => (
                  <React.Fragment key={digest.weekSlug}>
                    <tr>
                      <td
                        colSpan={2}
                        style={{
                          padding: '9px 14px',
                          background: colors.cardHover,
                          borderRadius: radius.md,
                        }}
                      >
                        <span style={{ fontSize: '13.5px', fontWeight: 800, color: colors.textPrimary }}>
                          📅 {digest.dateRangeText}
                        </span>
                        <span
                          style={{
                            fontSize: '10.5px',
                            fontWeight: 700,
                            color: colors.accentSoft,
                            background: 'rgba(56,189,248,0.14)',
                            padding: '2px 9px',
                            borderRadius: '999px',
                            marginInlineStart: spacing.sm,
                          }}
                        >
                          {digest.weekSlug}
                        </span>
                        <a
                          href={digest.sourceUrl}
                          target="_blank"
                          rel="noreferrer"
                          style={{ fontSize: '11px', color: colors.accentSoft, float: 'left' }}
                        >
                          דיגסט מלא ←
                        </a>
                      </td>
                    </tr>
                    {digest.items.length === 0 ? (
                      <tr>
                        <td colSpan={2} style={{ padding: '4px 14px 2px', fontSize: '12.5px', color: colors.textFaint }}>
                          לא חולצו פריטים מהעדכון הזה.
                        </td>
                      </tr>
                    ) : (
                      digest.items.map((item, idx) => (
                        <tr key={idx} style={{ background: colors.surface }}>
                          <td
                            style={{
                              padding: '10px 14px',
                              width: '220px',
                              verticalAlign: 'top',
                              borderInlineStart: `3px solid ${colors.violet}`,
                              borderStartStartRadius: idx === 0 ? 0 : radius.sm,
                              borderEndStartRadius: radius.sm,
                            }}
                          >
                            <span
                              style={{
                                display: 'inline-block',
                                fontSize: '12.5px',
                                fontWeight: 700,
                                color: colors.textPrimary,
                                background: colors.cardHover,
                                padding: '2px 9px',
                                borderRadius: radius.sm,
                              }}
                            >
                              {item.name}
                            </span>
                          </td>
                          <td
                            style={{
                              padding: '10px 14px',
                              fontSize: '13px',
                              color: colors.textSecondary,
                              lineHeight: 1.65,
                              borderEndEndRadius: radius.sm,
                              borderStartEndRadius: radius.sm,
                            }}
                          >
                            {item.description}
                          </td>
                        </tr>
                      ))
                    )}
                  </React.Fragment>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </Card>
  );
};

export default ClaudeCodeUpdatesHistoryTable;
