import React from 'react';
import { useClaudeCodeDigestHistory } from '../hooks/useClaudeCodeDigestHistory';
import { colors, radius } from '../styles/theme';
import { Card } from './ui/Card';

// טבלת-היסטוריה: כל הפריטים/הפיצ'רים שהוזכרו בכל שבוע שנבדק עד כה
// (לא רק השבוע האחרון, כמו ב-ClaudeCodeUpdatesCard) - שורה אחת לכל
// פריט, השבוע העדכני ביותר ראשון (אותו סדר שמגיע מהשרת)
export const ClaudeCodeUpdatesHistoryTable: React.FC = () => {
  const { digests, isLoading, error } = useClaudeCodeDigestHistory();

  const rows = digests.flatMap((digest) =>
    digest.items.map((item, idx) => ({
      key: `${digest.weekSlug}-${idx}`,
      dateRangeText: digest.dateRangeText,
      weekSlug: digest.weekSlug,
      name: item.name,
      description: item.description,
    }))
  );

  return (
    <Card title="היסטוריית עדכוני Claude Code">
      {error && <div style={{ color: colors.dangerSoft, fontSize: '13px' }}>{error}</div>}

      {!error && isLoading && <div style={{ color: colors.textFaint, fontSize: '13px' }}>טוען...</div>}

      {!error && !isLoading && (
        <div style={{ overflowX: 'auto', background: colors.surface, borderRadius: radius.lg, border: `1px solid ${colors.border}` }}>
          <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'right', color: colors.textSecondary, fontSize: '13px' }}>
            <thead>
              <tr style={{ background: colors.card, borderBottom: `1px solid ${colors.border}` }}>
                <th style={{ padding: '12px' }}>תאריך/שבוע</th>
                <th style={{ padding: '12px' }}>פריט</th>
                <th style={{ padding: '12px' }}>הסבר ורלוונטיות</th>
              </tr>
            </thead>
            <tbody>
              {rows.length === 0 ? (
                <tr>
                  <td colSpan={3} style={{ textAlign: 'center', padding: '24px', color: colors.textFaint }}>
                    עוד לא נבדק אף שבוע - לחץ "בדוק עכשיו" בכרטיס שלמעלה.
                  </td>
                </tr>
              ) : (
                rows.map((row) => (
                  <tr key={row.key} style={{ borderBottom: `1px solid ${colors.borderSubtle}`, background: colors.surfaceRaised }}>
                    <td style={{ padding: '12px', whiteSpace: 'nowrap', fontSize: '12px', color: colors.textFaint }}>
                      {row.dateRangeText}
                    </td>
                    <td style={{ padding: '12px', fontWeight: 'bold', color: colors.textPrimary, whiteSpace: 'nowrap' }}>
                      {row.name}
                    </td>
                    <td style={{ padding: '12px', lineHeight: 1.6 }}>{row.description}</td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  );
};

export default ClaudeCodeUpdatesHistoryTable;
