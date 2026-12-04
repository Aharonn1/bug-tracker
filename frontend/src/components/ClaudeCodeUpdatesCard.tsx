import React from 'react';
import { useClaudeCodeDigest } from '../hooks/useClaudeCodeDigest';
import { colors, radius, spacing } from '../styles/theme';
import { Card } from './ui/Card';

// כרטיס "הכתבה הראשית" - השבוע האחרון שנבדק, בעיצוב דמוי-יומן/עיתון: מסגרת
// עליונה צבעונית, תאריך בולט, וכל תכונה כ"רשומה" נפרדת עם פס-הדגשה בצד
// (לא עוד רשימת-תבליטים שטוחה). הנתונים זהים למה שהיה - זה רק עיצוב
export const ClaudeCodeUpdatesCard: React.FC = () => {
  const { digest, isLoading, error, checkNow, isChecking, checkError } = useClaudeCodeDigest();

  return (
    <Card padded={false} style={{ overflow: 'hidden' }}>
      <div
        style={{
          background: 'linear-gradient(135deg, rgba(124,58,237,0.16), rgba(56,189,248,0.1))',
          borderBottom: `1px solid ${colors.border}`,
          padding: `${spacing.lg} ${spacing.xl}`,
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: spacing.md,
          flexWrap: 'wrap',
        }}
      >
        <div>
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
            📰 יומן Claude Code
          </div>
          <div style={{ fontSize: '15px', fontWeight: 800, color: colors.textPrimary }}>
            מה חדש בכלי-הפיתוח של הצוות
          </div>
        </div>
        <button
          onClick={checkNow}
          disabled={isChecking}
          style={{
            padding: '7px 16px',
            borderRadius: radius.md,
            border: 'none',
            background: isChecking ? colors.border : 'linear-gradient(135deg, #7c3aed, #2563eb)',
            color: '#fff',
            fontSize: '12.5px',
            fontWeight: 700,
            cursor: isChecking ? 'default' : 'pointer',
          }}
        >
          {isChecking ? 'בודק...' : '🔍 בדוק עכשיו'}
        </button>
      </div>

      <div style={{ padding: `${spacing.lg} ${spacing.xl}` }}>
        {error && <div style={{ color: colors.dangerSoft, fontSize: '13px' }}>{error}</div>}
        {checkError && <div style={{ color: colors.dangerSoft, fontSize: '12px', marginBottom: '10px' }}>{checkError}</div>}

        {!error && isLoading && <div style={{ color: colors.textFaint, fontSize: '13px' }}>טוען...</div>}

        {!error && !isLoading && !digest && (
          <div style={{ color: colors.textFaint, fontSize: '13px' }}>
            עוד לא בוצעה בדיקה - לחץ "בדוק עכשיו" כדי לשלוף את העדכון האחרון.
          </div>
        )}

        {digest && (
          <>
            <div style={{ display: 'flex', alignItems: 'baseline', gap: spacing.sm, marginBottom: spacing.md, flexWrap: 'wrap' }}>
              <span style={{ fontSize: '20px', fontWeight: 800, color: colors.textPrimary }}>
                {digest.dateRangeText}
              </span>
              <span
                style={{
                  fontSize: '11px',
                  fontWeight: 700,
                  color: colors.accentSoft,
                  background: 'rgba(56,189,248,0.12)',
                  padding: '2px 10px',
                  borderRadius: '999px',
                }}
              >
                {digest.weekSlug}
              </span>
            </div>

            {digest.items.length === 0 ? (
              <div style={{ fontSize: '13px', color: colors.textFaint, marginBottom: spacing.md }}>
                לא חולצו פריטים מהעדכון הזה.
              </div>
            ) : (
              <div style={{ display: 'flex', flexDirection: 'column', gap: spacing.sm, marginBottom: spacing.lg }}>
                {digest.items.map((item, idx) => (
                  <div
                    key={idx}
                    style={{
                      borderInlineStart: `3px solid ${colors.violet}`,
                      background: colors.surface,
                      borderRadius: `0 ${radius.md} ${radius.md} 0`,
                      padding: '10px 14px',
                    }}
                  >
                    <div
                      style={{
                        display: 'inline-block',
                        fontSize: '12.5px',
                        fontWeight: 700,
                        color: colors.textPrimary,
                        background: colors.cardHover,
                        padding: '2px 9px',
                        borderRadius: radius.sm,
                        marginBottom: '6px',
                      }}
                    >
                      {item.name}
                    </div>
                    <div style={{ fontSize: '13.5px', color: colors.textSecondary, lineHeight: 1.7 }}>
                      {item.description}
                    </div>
                  </div>
                ))}
              </div>
            )}

            <div style={{ borderTop: `1px dashed ${colors.borderSubtle}`, paddingTop: spacing.sm, display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: spacing.sm }}>
              <a href={digest.sourceUrl} target="_blank" rel="noreferrer" style={{ fontSize: '12px', color: colors.accentSoft }}>
                הדיגסט המלא באתר הרשמי ←
              </a>
              <span style={{ fontSize: '11px', color: colors.textFaint }}>
                נבדק לאחרונה: {new Date(digest.detectedAt).toLocaleString('he-IL')} · בדיקה אוטומטית פעם ביום
              </span>
            </div>
          </>
        )}
      </div>
    </Card>
  );
};

export default ClaudeCodeUpdatesCard;
