import React, { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { telemetryService } from '../api/telemetryService';
import { colors, radius, spacing } from '../styles/theme';
import type { InternetReportDto } from '../types/telemetry.types';
import { describeGatewayStatus } from '../utils/describeConnection';
import { byHourOfDay, describePattern, hourLabel, type HourOfDay } from '../utils/internetHistory';

const PLOT_HEIGHT = 90;
const AXIS_HOURS = [0, 6, 12, 18];

const percent = (h: HourOfDay) => (h.checks === 0 ? 0 : Math.round((100 * h.problems) / h.checks));
const hourDetails = (h: HourOfDay) =>
  h.checks === 0 ? `${hourLabel(h.hour)}: לא היו בדיקות` : `${hourLabel(h.hour)}: בעיה ב-${h.problems} מתוך ${h.checks} בדיקות (${percent(h)}%)`;

// ציר הזמן משמאל לימין גם בעברית, כמו בשאר הגרפים באתר
const HourChart: React.FC<{ hours: HourOfDay[] }> = ({ hours }) => {
  const [active, setActive] = useState<HourOfDay | null>(null);

  return (
    <div onMouseLeave={() => setActive(null)}>
      <div style={{ fontSize: '12px', color: colors.textMuted, marginBottom: '6px', minHeight: '18px' }}>
        {active ? hourDetails(active) : 'אחוז הבדיקות עם בעיה, לפי שעה ביום'}
      </div>
      <div dir="ltr" style={{ display: 'flex', gap: '8px' }}>
        <div style={{ height: PLOT_HEIGHT, display: 'flex', flexDirection: 'column', justifyContent: 'space-between', fontSize: '10.5px', lineHeight: 1, color: colors.textFaint }}>
          <span>100%</span><span>50%</span><span>0%</span>
        </div>
        <div style={{ flex: 1 }}>
          <div style={{ display: 'flex', height: PLOT_HEIGHT, borderBottom: `1px solid ${colors.border}` }}>
            {hours.map((h) => (
              <div
                key={h.hour}
                onMouseEnter={() => setActive(h)}
                style={{ flex: 1, display: 'flex', alignItems: 'flex-end', justifyContent: 'center', padding: '0 1px', backgroundColor: active === h ? colors.cardHover : 'transparent' }}
              >
                <div style={{ width: '100%', maxWidth: '24px', height: `${percent(h)}%`, minHeight: h.problems > 0 ? '2px' : 0, backgroundColor: colors.accentSoft, borderRadius: '4px 4px 0 0' }} />
              </div>
            ))}
          </div>
          <div style={{ display: 'flex', marginTop: '4px' }}>
            {hours.map((h) => (
              <span key={h.hour} style={{ flex: 1, textAlign: 'center', fontSize: '10.5px', color: colors.textFaint, whiteSpace: 'nowrap', overflow: 'visible', width: 0 }}>
                {AXIS_HOURS.includes(h.hour) ? hourLabel(h.hour) : ''}
              </span>
            ))}
          </div>
        </div>
      </div>
    </div>
  );
};

const format = (value: number | null, unit: string) => (value === null ? 'לא נבדק' : `${Math.round(value)} ${unit}`);

const REPORT_COLUMNS = ['מתי', 'תוצאה', 'הורדה', 'העלאה', 'זמן תגובה', 'ניתוקים', 'נט המשפט', 'ספק', 'מי נבדק'];

const reportCells = (r: InternetReportDto) => [
  new Date(r.checkedAt).toLocaleString('he-IL', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }),
  r.verdict,
  format(r.downloadMbps, 'Mbps'),
  format(r.uploadMbps, 'Mbps'),
  format(r.latencyMs, 'ms'),
  `${r.pingFailures} מתוך ${r.pingAttempts}`,
  r.gatewayStatus ? describeGatewayStatus(r.gatewayStatus).label : 'לא נבדק',
  r.provider ?? 'לא ידוע',
  `${r.userName ?? 'לא ידוע'}${r.automatic ? '' : ' (ידני)'}`,
];

const Reports: React.FC<{ reports: InternetReportDto[] }> = ({ reports }) => (
  <div style={{ marginTop: spacing.md }}>
    <div style={{ fontSize: '12.5px', fontWeight: 600, color: colors.textSecondary, marginBottom: '6px' }}>דוחות שנשמרו ({reports.length})</div>
    {reports.length === 0 ? (
      <p style={{ margin: 0, fontSize: '12.5px', color: colors.textFaint }}>עוד אין דוחות. הם נשמרים לבד 3 פעמים ביום, כשהאתר פתוח אצל מישהו במשרד.</p>
    ) : (
      <div style={{ maxHeight: '280px', overflow: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '12px', textAlign: 'right', whiteSpace: 'nowrap' }}>
          <thead>
            <tr>{REPORT_COLUMNS.map((c) => <th key={c} style={{ padding: '6px 8px', color: colors.textFaint, fontWeight: 600, position: 'sticky', top: 0, backgroundColor: colors.surface }}>{c}</th>)}</tr>
          </thead>
          <tbody>
            {reports.map((r) => (
              <tr key={r.id} style={{ borderTop: `1px solid ${colors.borderSubtle}` }}>
                {reportCells(r).map((cell, i) => <td key={REPORT_COLUMNS[i]} style={{ padding: '6px 8px', color: colors.textSecondary }}><bdi>{cell}</bdi></td>)}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    )}
  </div>
);

export const OfficeInternetHistory: React.FC<{ tenantId: string }> = ({ tenantId }) => {
  const { data, error } = useQuery({
    queryKey: ['office-internet-history', tenantId],
    queryFn: () => telemetryService.getOfficeInternetHistory(tenantId),
  });

  const note = { margin: 0, fontSize: '12.5px', color: colors.textFaint };
  const hours = data ? byHourOfDay(data) : [];
  const checks = hours.reduce((sum, h) => sum + h.checks, 0);
  const serverProblems = data?.hours.reduce((sum, h) => sum + h.serverProblems, 0) ?? 0;

  return (
    <div style={{ marginBottom: spacing.md, padding: spacing.md, backgroundColor: colors.surface, border: `1px solid ${colors.borderSubtle}`, borderRadius: radius.lg }}>
      <div style={{ fontSize: '13px', fontWeight: 600, color: colors.textSecondary, marginBottom: '8px' }}>האינטרנט של המשרד, 30 הימים האחרונים</div>
      {error ? <p style={{ ...note, color: colors.dangerSoft }}>{error.message}</p>
        : !data ? <p style={note}>טוען...</p>
        : checks === 0 ? <p style={note}>עוד אין בדיקות. הן נאספות לבד בכל כניסה של עובד לאתר.</p>
        : (
          <>
            <div style={{ fontSize: '14px', fontWeight: 600, color: colors.textPrimary, marginBottom: '8px' }}>{describePattern(hours)}</div>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: spacing.lg, fontSize: '12.5px', color: colors.textFaint, marginBottom: spacing.md }}>
              {[
                ['עובדים שנתקלו בבעיה', `${data.usersWithProblem} מתוך ${data.usersChecked}`],
                ['זמן תגובה ממוצע', format(data.averageLatencyMs, 'ms')],
                ['הורדה ממוצעת', format(data.averageDownloadMbps, 'Mbps')],
                ['העלאה ממוצעת', format(data.averageUploadMbps, 'Mbps')],
                ...(serverProblems > 0 ? [['בדיקות שבהן האיטיות הייתה אצלנו', `${serverProblems} מתוך ${checks}`]] : []),
              ].map(([label, value]) => (
                <span key={label}>{label}: <bdi style={{ color: colors.textSecondary, fontWeight: 600 }}>{value}</bdi></span>
              ))}
            </div>
            <HourChart hours={hours} />
            <details style={{ marginTop: spacing.sm, fontSize: '12.5px', color: colors.textMuted }}>
              <summary style={{ cursor: 'pointer' }}>הצג כרשימה</summary>
              <ul style={{ margin: '6px 0 0', paddingInlineStart: '18px', lineHeight: 1.8 }}>
                {hours.filter((h) => h.checks > 0).map((h) => <li key={h.hour}>{hourDetails(h)}</li>)}
              </ul>
            </details>
          </>
        )}
      {data && <Reports reports={data.reports} />}
    </div>
  );
};
