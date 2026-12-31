import React from 'react';
import { colors, radius } from '../styles/theme';
import { estimateTransferTimeMs, formatDuration, type SpeedResult } from '../utils/measureSpeed';
import { describeDownloadSpeed, describeReliability, describeUploadSpeed } from '../utils/describeConnection';

// משרדים גדולים יכולים לקבל קבצים עד כ-3GB (לרוב קטן משמעותית מזה, אבל
// זו התקרה שצריך לדעת עליה) - מציגים טווח שלם במקום רק את קובץ הבדיקה
// (5MB) עצמו, כדי לענות ישירות על "כמה זמן זה באמת ייקח לי"
const FILE_SIZE_PRESETS = [
  { label: 'מסמך בודד', bytes: 5 * 1024 * 1024 },
  { label: 'תיק בינוני', bytes: 500 * 1024 * 1024 },
  { label: 'תיק גדול', bytes: 1024 * 1024 * 1024 },
  { label: 'תיק ענק (עד כ-3GB)', bytes: 3 * 1024 * 1024 * 1024 },
];

const UPLOAD_SIZE_PRESETS = [
  { label: 'מסמך בודד (5MB)', bytes: 5 * 1024 * 1024 },
  { label: 'כמה סריקות (50MB)', bytes: 50 * 1024 * 1024 },
];

const DIRECTIONS = {
  download: { title: 'הורדה', describe: describeDownloadSpeed, presets: FILE_SIZE_PRESETS },
  upload: { title: 'העלאה', describe: describeUploadSpeed, presets: UPLOAD_SIZE_PRESETS },
};

export const SpeedResultBox: React.FC<{
  direction: 'download' | 'upload';
  result: SpeedResult;
}> = ({ direction, result }) => {
  const { title, describe, presets } = DIRECTIONS[direction];
  const { avgMbps, minMbps, maxMbps } = result;
  const speed = avgMbps === null ? null : describe(avgMbps);
  const reliability = describeReliability(result);

  return (
    <div
      style={{
        marginTop: '14px',
        padding: '10px 12px',
        backgroundColor: colors.surface,
        border: `1px solid ${colors.borderSubtle}`,
        borderRadius: radius.sm,
      }}
    >
      <div style={{ fontSize: '12.5px', color: colors.textSecondary, marginBottom: '2px' }}>{title}</div>
      {avgMbps === null || speed === null ? (
        <div style={{ fontSize: '12.5px', lineHeight: 1.6, color: colors.dangerSoft }}>
          כל {result.totalAttempts} הניסיונות נכשלו - ייתכן שהחיבור מנותק כרגע.
        </div>
      ) : (
        <>
          <div style={{ fontSize: '16px', fontWeight: 700, color: colors.textPrimary, marginBottom: '2px' }}>
            {avgMbps.toFixed(1)} Mbps (ממוצע)
          </div>
          <div style={{ fontSize: '11.5px', color: colors.textMuted, marginBottom: '8px' }}>
            הכי איטי {minMbps!.toFixed(1)}, הכי מהיר {maxMbps!.toFixed(1)} · {result.successCount} מתוך {result.totalAttempts} ניסיונות הצליחו
          </div>
          <div style={{ fontSize: '12.5px', lineHeight: 1.6, color: speed.color, marginBottom: '10px' }}>{speed.text}</div>

          {reliability && (
            <div style={{ fontSize: '12.5px', lineHeight: 1.6, color: colors.warningSoft, marginBottom: '12px' }}>⚠️ {reliability}</div>
          )}

          <div style={{ borderTop: `1px solid ${colors.borderSubtle}`, paddingTop: '10px' }}>
            <div style={{ fontSize: '11.5px', color: colors.textMuted, marginBottom: '6px' }}>
              זמן {title} משוער, לפי המהירות שנמדדה:
            </div>
            <div style={{ display: 'grid', gap: '4px' }}>
              {presets.map((preset) => (
                <div key={preset.label} style={{ display: 'flex', justifyContent: 'space-between', fontSize: '12.5px' }}>
                  <span style={{ color: colors.textSecondary }}>{preset.label}</span>
                  <span style={{ color: colors.textPrimary, fontWeight: 600 }}>
                    {formatDuration(estimateTransferTimeMs(preset.bytes, avgMbps))}
                  </span>
                </div>
              ))}
            </div>
          </div>
        </>
      )}
    </div>
  );
};
