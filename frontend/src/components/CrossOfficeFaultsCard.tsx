import React, { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { incidentService } from '../api/incidentService';
import { getTenantDisplayName } from '../constants/tenantDisplayNames';
import { useAuth } from '../hooks/useAuth';
import { colors, radius } from '../styles/theme';
import { UserRole } from '../types/auth.types';
import type { SystemIncident } from '../types/bug.types';
import { IncidentDetailsModal } from './IncidentDetailsModal';
import { Card } from './ui/Card';

const POLL_INTERVAL_MS = 2 * 60 * 1000;
const MAX_OFFICE_NAMES = 6;

const formatTime = (iso: string) =>
  new Date(iso).toLocaleString('he-IL', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });

// אותה תקלה בכמה משרדים כאירוע אחד. מוצג רק למנהל-על, ורק כשיש אירוע כזה
export const CrossOfficeFaultsCard: React.FC = () => {
  const { user } = useAuth();
  const [details, setDetails] = useState<SystemIncident | null>(null);
  const { data: faults } = useQuery({
    // תחת 'incidents', כדי שהעדכון בזמן אמת וסימון כפתורה ירעננו גם את זה
    queryKey: ['incidents', 'crossOffice'],
    queryFn: () => incidentService.getCrossOffice(),
    enabled: user?.role === UserRole.SiteAdmin,
    refetchInterval: POLL_INTERVAL_MS,
  });

  if (!faults?.length) return null;

  const openDetails = (id: number) =>
    incidentService.getById(id).then(setDetails).catch((err: Error) => alert(`שגיאה: ${err.message}`));

  return (
    <>
      <Card title="🌐 אותה תקלה בכמה משרדים" style={{ marginBottom: '24px', borderColor: colors.dangerBorder }}>
        <p style={{ margin: '0 0 12px', fontSize: '13px', color: colors.textMuted }}>
          תקלות פתוחות שדווחו ב-24 השעות האחרונות ביותר ממשרד אחד. כנראה שהבעיה אצלנו ולא אצל לקוח מסוים.
        </p>
        <div style={{ display: 'flex', flexDirection: 'column', gap: '10px' }}>
          {faults.map((fault) => (
            <div
              key={fault.latestIncidentId}
              style={{ padding: '12px 14px', background: colors.surfaceRaised, border: `1px solid ${colors.border}`, borderRadius: radius.md }}
            >
              <div style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: '10px' }}>
                <span style={{ padding: '3px 10px', borderRadius: '999px', background: colors.dangerBg, color: colors.dangerSoft, fontSize: '12px', fontWeight: 700, whiteSpace: 'nowrap' }}>
                  {fault.tenantIds.length} משרדים
                </span>
                <span style={{ color: colors.textPrimary, fontWeight: 600, fontSize: '14px' }}>{fault.hebrewDescription}</span>
                <button
                  onClick={() => openDetails(fault.latestIncidentId)}
                  style={{ marginInlineStart: 'auto', padding: '4px 10px', background: 'transparent', border: `1px solid ${colors.border}`, borderRadius: radius.md, color: colors.textSecondary, fontSize: '12px', cursor: 'pointer' }}
                >
                  פרטי המקרה האחרון ›
                </button>
              </div>
              {fault.errorMessage !== fault.hebrewDescription && (
                <div style={{ marginTop: '6px', fontSize: '12px', color: colors.textMuted, overflowWrap: 'anywhere' }}>{fault.errorMessage}</div>
              )}
              <div style={{ marginTop: '6px', fontSize: '12px', color: colors.textSecondary }}>
                {fault.tenantIds.slice(0, MAX_OFFICE_NAMES).map((id) => getTenantDisplayName(id)).join(' · ')}
                {fault.tenantIds.length > MAX_OFFICE_NAMES && ` ועוד ${fault.tenantIds.length - MAX_OFFICE_NAMES}`}
              </div>
              <div style={{ marginTop: '6px', fontSize: '12px', color: colors.textMuted }}>
                {fault.occurrencesCount} דיווחים בסך הכול · לראשונה {formatTime(fault.firstSeenAt)} · לאחרונה {formatTime(fault.lastSeenAt)}
              </div>
            </div>
          ))}
        </div>
      </Card>
      <IncidentDetailsModal incident={details} onClose={() => setDetails(null)} />
    </>
  );
};
