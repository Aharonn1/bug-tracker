import React, { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { incidentService } from '../api/incidentService';
import { useAuth } from '../hooks/useAuth';
import { UserRole } from '../types/auth.types';
import type { SystemIncident, TraceEvent } from '../types/bug.types';

const KIND_LABELS: Record<TraceEvent['kind'], string> = {
  request: 'בקשה לשרת',
  database: 'מסד הנתונים',
  dependency: 'שירות חיצוני',
  exception: 'חריגה בשרת',
  log: 'לוג בשרת',
};

// "מה קרה בשרת ובמסד" בהופעה האחרונה של התקלה. נטען רק בלחיצה, כי כל טעינה
// היא שאילתה ל-Azure Monitor. מנהל-על בלבד, כמו ה-endpoint עצמו
export const IncidentTraceSection: React.FC<{ incident: SystemIncident }> = ({ incident }) => {
  const { user } = useAuth();
  const [open, setOpen] = useState(false);
  const { data: events, isFetching, isError, refetch } = useQuery({
    queryKey: ['incidentTrace', incident.incidentId, incident.lastTraceId],
    queryFn: () => incidentService.getTrace(incident.incidentId),
    enabled: open,
  });

  if (user?.role !== UserRole.SiteAdmin || !incident.lastTraceId) return null;

  const start = events?.length ? new Date(events[0].at).getTime() : 0;

  return (
    <section>
      <div style={{ fontSize: '12px', color: '#90a0b5', fontWeight: 600, marginBottom: '6px' }}>
        🔎 מה קרה בשרת ובמסד בהופעה האחרונה
      </div>
      <div style={{ color: '#90a0b5', fontSize: '11px', marginBottom: '8px' }}>
        מזהה מעקב: <span dir="ltr" style={{ fontFamily: 'monospace', userSelect: 'all' }}>{incident.lastTraceId}</span>
      </div>

      {(!open || !isFetching) && (
        <button
          onClick={() => (open ? refetch() : setOpen(true))}
          style={{ padding: '6px 12px', background: '#1e293b', border: '1px solid #334155', borderRadius: '6px', color: '#7dd3fc', fontSize: '12px', cursor: 'pointer' }}
        >
          {open ? 'רענן' : 'הצג שלב אחר שלב'}
        </button>
      )}
      {open && isFetching && <div style={{ color: '#94a3b8', fontSize: '13px' }}>טוען מ-Azure...</div>}

      {open && !isFetching && isError && (
        <div style={{ color: '#fca5a5', fontSize: '13px', marginTop: '8px' }}>לא הצלחנו לטעון את המעקב מ-Azure. אפשר לנסות שוב.</div>
      )}
      {open && !isFetching && !isError && events === null && (
        <div style={{ color: '#94a3b8', fontSize: '13px', marginTop: '8px' }}>הגישה ללוגים של Azure לא מוגדרת בשרת.</div>
      )}
      {open && !isFetching && !isError && events?.length === 0 && (
        <div style={{ color: '#94a3b8', fontSize: '13px', marginTop: '8px', lineHeight: 1.7 }}>
          אין רישום של הפעולה הזו בשרת. אם התקלה קרתה בדקות האחרונות, הלוגים עוד בדרך.
          אחרת, ייתכן שהבקשה לא הגיעה לשרת (בעיית רשת אצל הלקוח), שהשרת היה בעומס ושמר רק חלק
          מהלוגים, או שעברו 30 יום והלוגים נמחקו.
        </div>
      )}
      {open && !isFetching && !isError && !!events?.length && (
        <ol style={{ listStyle: 'none', margin: '10px 0 0', padding: 0, display: 'flex', flexDirection: 'column', gap: '6px' }}>
          {events.map((e, index) => (
            <li
              key={index}
              style={{
                background: '#131f37',
                border: '1px solid #1e293b',
                borderInlineStart: `3px solid ${e.success ? '#4ade80' : '#f87171'}`,
                borderRadius: '8px',
                padding: '8px 12px',
                fontSize: '12px',
              }}
            >
              <div style={{ display: 'flex', justifyContent: 'space-between', gap: '8px', color: '#94a3b8' }}>
                <span style={{ color: e.success ? '#e2e8f0' : '#fca5a5', fontWeight: 600 }}>
                  {KIND_LABELS[e.kind]}{e.success ? '' : ' · נכשל'}
                </span>
                <span dir="ltr">
                  +{new Date(e.at).getTime() - start}ms{e.durationMs != null && ` · ${Math.round(e.durationMs)}ms`}
                </span>
              </div>
              <div dir="ltr" style={{ color: '#cbd5e1', fontFamily: 'monospace', textAlign: 'left', marginTop: '4px', wordBreak: 'break-word' }}>{e.title}</div>
              {e.detail && (
                <div dir="ltr" style={{ color: '#94a3b8', fontFamily: 'monospace', fontSize: '11px', textAlign: 'left', marginTop: '2px', whiteSpace: 'pre-wrap', wordBreak: 'break-word', maxHeight: '120px', overflowY: 'auto' }}>{e.detail}</div>
              )}
            </li>
          ))}
        </ol>
      )}
    </section>
  );
};
