import React from 'react';
import { useClaudeCodeDigest } from '../hooks/useClaudeCodeDigest';
import { colors } from '../styles/theme';
import { Card } from './ui/Card';

// כרטיס-מידע: מה החדש והכי קריטי ב-Claude Code (כלי-הפיתוח של הצוות),
// לפי הדף הרשמי code.claude.com/docs/en/whats-new.md. בדיקה אוטומטית רצה
// פעם ביום ברקע (ClaudeCodeUpdateCheckWorker) - "בדוק עכשיו" רק דוחף את
// הבדיקה הבאה להתבצע מיד
export const ClaudeCodeUpdatesCard: React.FC = () => {
  const { digest, isLoading, error, checkNow, isChecking, checkError } = useClaudeCodeDigest();

  return (
    <Card
      title="מה חדש ב-Claude Code"
      action={
        <button
          onClick={checkNow}
          disabled={isChecking}
          style={{
            padding: '6px 14px',
            borderRadius: '8px',
            border: `1px solid ${colors.border}`,
            backgroundColor: 'transparent',
            color: isChecking ? colors.textFaint : colors.textMuted,
            fontSize: '12px',
            cursor: isChecking ? 'default' : 'pointer',
          }}
        >
          {isChecking ? 'בודק...' : 'בדוק עכשיו'}
        </button>
      }
    >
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
          <div style={{ fontSize: '12px', color: colors.textFaint, marginBottom: '6px' }}>
            {digest.dateRangeText} · {digest.weekSlug}
          </div>
          {digest.items.length === 0 ? (
            <div style={{ fontSize: '13px', color: colors.textFaint, marginBottom: '12px' }}>
              לא חולצו פריטים מהעדכון הזה.
            </div>
          ) : (
            <ul style={{ margin: '0 0 12px', padding: 0, listStyle: 'none' }}>
              {digest.items.map((item, idx) => (
                <li key={idx} style={{ fontSize: '14px', color: colors.textPrimary, lineHeight: 1.7, marginBottom: '8px' }}>
                  <span style={{ fontWeight: 600 }}>{item.name}</span>
                  {' — '}
                  <span>{item.description}</span>
                </li>
              ))}
            </ul>
          )}
          <a
            href={digest.sourceUrl}
            target="_blank"
            rel="noreferrer"
            style={{ fontSize: '12px', color: colors.accentSoft }}
          >
            הדיגסט המלא באתר הרשמי ←
          </a>
          <div style={{ fontSize: '11px', color: colors.textFaint, marginTop: '14px' }}>
            נבדק לאחרונה: {new Date(digest.detectedAt).toLocaleString('he-IL')} · בדיקה אוטומטית רצה פעם ביום
          </div>
        </>
      )}
    </Card>
  );
};

export default ClaudeCodeUpdatesCard;
