import React, { useMemo, useState } from 'react';
import { IncidentSeverity, type IncidentFilters, type IncidentStats, type SystemIncident } from '../types/bug.types';
import { colors, radius } from '../styles/theme';
import { getEmployeeReporters } from '../constants/tenantDisplayNames';
import { SectionHeader } from '../components/ui/SectionHeader';
import { CrossOfficeFaultsCard } from '../components/CrossOfficeFaultsCard';
import { OpsSummaryPanel } from '../components/OpsSummaryPanel';
import { UserActivitySummary } from '../components/UserActivitySummary';
import { KeyMetricsRow } from '../components/metrics/KeyMetricsRow';
import { SeverityBreakdownCard } from '../components/metrics/SeverityBreakdownCard';
import { IncidentTrendCard, formatDay } from '../components/metrics/IncidentTrendCard';
import { IncidentTable } from '../components/IncidentTable';
import { Pager } from '../components/ui/Pager';

const SEVERITY_LABELS: Record<IncidentSeverity, string> = {
  [IncidentSeverity.Critical]: 'קריטי',
  [IncidentSeverity.High]: 'גבוה',
  [IncidentSeverity.Medium]: 'בינוני',
  [IncidentSeverity.Low]: 'נמוך',
};

interface IncidentsPageProps {
  incidents: SystemIncident[];
  stats: IncidentStats | undefined;
  totalCount: number;
  page: number;
  setPage: (page: number) => void;
  pageSize: number;
  loading: boolean;
  fetching: boolean;
  error: string | null;
  filters: IncidentFilters;
  setFilters: (change: Partial<IncidentFilters>) => void;
  resolveIncident: (id: number, resolutionNotes?: string) => void;
  reload: () => void;
}

export const IncidentsPage: React.FC<IncidentsPageProps> = ({
  incidents,
  stats,
  totalCount,
  page,
  setPage,
  pageSize,
  loading,
  fetching,
  error,
  filters,
  setFilters,
  resolveIncident,
  reload,
}) => {
  const [selectedUser, setSelectedUser] = useState<string | null>(null);
  const { unresolvedOnly, severity: selectedSeverity, createdOn: selectedDay } = filters;

  // תצוגת "פעילות עובדים" מיועדת למנהל/ת המשרד - לא רלוונטי להציג שם את
  // ה-SiteAdmin (מנהל-על חוצה-לקוחות): הפעילות שלו היא בדיקות/ניהול, לא
  // עובד שנתקל בתקלה. תקרית שדווחה רק על ידו מצטרפת ל"לא מזוהה", לא נעלמת -
  // חוץ מ"המשרד הראשי" עצמו, שהוא בפועל חשבונו האישי (getEmployeeReporters)
  const incidentUserCounts = useMemo(() => {
    const counts: Record<string, number> = {};
    for (const incident of incidents) {
      const employeeReporters = getEmployeeReporters(incident.tenantId, incident.reportedByUsers);
      if (employeeReporters.length === 0) {
        counts['לא מזוהה'] = (counts['לא מזוהה'] || 0) + 1;
        continue;
      }
      for (const reporter of employeeReporters) {
        counts[reporter.userName] = (counts[reporter.userName] || 0) + reporter.occurrenceCount;
      }
    }
    return counts;
  }, [incidents]);

  // חומרה ויום מסוננים בשרת, על כל התקלות. הסינון לפי משתמש הוא רק בתוך
  // העמוד שנטען, כמו פילוח המשתמשים שממנו בוחרים
  const visibleIncidents = useMemo(() => {
    if (!selectedUser) return incidents;
    return selectedUser === 'לא מזוהה'
      ? incidents.filter((i) => i.reportedByUsers.length === 0)
      : incidents.filter((i) => i.reportedByUsers.some((r) => r.userName === selectedUser));
  }, [incidents, selectedUser]);

  const activeFilters = [
    selectedUser && { key: 'user', label: `משתמש: ${selectedUser}`, clear: () => setSelectedUser(null) },
    selectedSeverity !== null && { key: 'severity', label: `חומרה: ${SEVERITY_LABELS[selectedSeverity]}`, clear: () => setFilters({ severity: null }) },
    selectedDay && { key: 'day', label: `יום: ${formatDay(selectedDay)}`, clear: () => setFilters({ createdOn: null }) },
  ].filter((f): f is { key: string; label: string; clear: () => void } => !!f);

  const selectStyle: React.CSSProperties = {
    backgroundColor: colors.card,
    color: colors.textSecondary,
    border: `1px solid ${colors.border}`,
    borderRadius: radius.md,
    padding: '8px 14px',
    fontSize: '13px',
    cursor: 'pointer',
  };

  return (
    <section>
      <SectionHeader
        title="מוקד בקרה ואירועי קצה (NOC)"
        subtitle="מעקב חריגות ותקלות במערכת"
        actions={
          <>
            <label style={{ display: 'flex', alignItems: 'center', gap: '8px', fontSize: '13px', color: colors.textSecondary, cursor: 'pointer' }}>
              <input
                type="checkbox"
                checked={unresolvedOnly}
                onChange={(e) => setFilters({ unresolvedOnly: e.target.checked })}
                style={{ cursor: 'pointer', accentColor: colors.accent }}
              />
              תקלות פתוחות בלבד
            </label>

            <button
              onClick={reload}
              style={{ ...selectStyle, cursor: 'pointer' }}
            >
              רענן נתונים ↻
            </button>
          </>
        }
      />

      <CrossOfficeFaultsCard />

      <OpsSummaryPanel />

      <UserActivitySummary
        title="פילוח תקלות לפי משתמש"
        counts={incidentUserCounts}
        selectedUser={selectedUser}
        onSelectUser={setSelectedUser}
      />

      {/* הגרפים/המדדים למטה מחושבים מהעמוד הנוכחי בלבד (לא מכל התוצאות
          שעונות לפילטר) - סביר כל עוד יש פחות תקריות מגודל העמוד; אם זה
          יהפוך לבעיה אמיתית בעתיד, זה ידרוש endpoint ייעודי לאגרגציה בצד
          השרת במקום לחשב מהרשימה שכבר הגיעה */}
      <div style={{ display: 'flex', flexDirection: 'column', gap: '16px', marginBottom: '24px' }}>
        <KeyMetricsRow stats={stats} />
        <div style={{ display: 'grid', gridTemplateColumns: 'minmax(280px, 1fr) minmax(280px, 1.4fr)', gap: '16px' }}>
          <SeverityBreakdownCard
            severityCounts={stats?.severityCounts ?? {}}
            selectedSeverity={selectedSeverity}
            onSelectSeverity={(severity) => setFilters({ severity })}
          />
          <IncidentTrendCard
            daily={stats?.daily ?? []}
            selectedDay={selectedDay}
            onSelectDay={(createdOn) => setFilters({ createdOn })}
          />
        </div>
      </div>

      {error && (
        <div
          style={{
            padding: '14px',
            backgroundColor: colors.dangerBg,
            border: `1px solid ${colors.dangerBorder}`,
            borderRadius: radius.md,
            color: colors.dangerSoft,
            marginBottom: '20px',
            fontSize: '13px',
          }}
        >
          {error}
        </div>
      )}

      {activeFilters.length > 0 && (
        <div
          style={{
            display: 'flex',
            alignItems: 'center',
            gap: '10px',
            flexWrap: 'wrap',
            padding: '10px 14px',
            marginBottom: '14px',
            backgroundColor: colors.surfaceRaised,
            border: `1px solid ${colors.accentSoft}`,
            borderRadius: radius.md,
            fontSize: '13px',
            color: colors.textSecondary,
          }}
        >
          <span>מציג {selectedUser ? `${visibleIncidents.length} תקלות מהעמוד הנוכחי` : `${totalCount} תקלות`} לפי:</span>
          {activeFilters.map((f) => (
            <span
              key={f.key}
              style={{
                display: 'flex',
                alignItems: 'center',
                gap: '6px',
                padding: '3px 6px 3px 10px',
                backgroundColor: colors.card,
                border: `1px solid ${colors.border}`,
                borderRadius: '999px',
                fontSize: '12px',
                color: colors.textPrimary,
              }}
            >
              {f.label}
              <button
                onClick={f.clear}
                aria-label={`הסר סינון: ${f.label}`}
                style={{
                  width: '16px',
                  height: '16px',
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  background: 'transparent',
                  border: 'none',
                  color: colors.textMuted,
                  cursor: 'pointer',
                  fontSize: '13px',
                  padding: 0,
                }}
              >
                ×
              </button>
            </span>
          ))}
          <button
            onClick={() => { setSelectedUser(null); setFilters({ severity: null, createdOn: null }); }}
            style={{
              marginRight: 'auto',
              padding: '4px 10px',
              background: 'transparent',
              border: `1px solid ${colors.border}`,
              borderRadius: '999px',
              color: colors.textMuted,
              fontSize: '11px',
              cursor: 'pointer',
            }}
          >
            נקה הכל ×
          </button>
        </div>
      )}

      {loading ? (
        <div style={{ textAlign: 'center', padding: '40px', color: colors.textFaint }}>טוען נתונים ממסד הנתונים...</div>
      ) : (
        <IncidentTable incidents={visibleIncidents} onResolve={resolveIncident} />
      )}

      <Pager page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={setPage} disabled={fetching} />
    </section>
  );
};

export default IncidentsPage;
