import type { CreateIncidentDto, DbOutageEntry, IncidentFilters, IncidentStats, OfficeIncidentSummary, PagedResult, SystemIncident } from "../types/bug.types";
import { API_BASE_URL, tenantHeaders } from '../config';
import { throwIfSessionExpired } from './sessionGuard';
import { getReportingTenantId } from '../utils/tenant';

const BASE_URL = `${API_BASE_URL}/api/Incidents`;

export const incidentService = {
  async getAll({ unresolvedOnly, severity, createdOn }: Partial<IncidentFilters>, page = 1, pageSize = 50): Promise<PagedResult<SystemIncident>> {
    const params = new URLSearchParams();
    if (unresolvedOnly) params.append('unresolvedOnly', 'true');
    if (severity) params.append('severity', String(severity));
    if (createdOn) params.append('createdOn', createdOn);
    params.append('page', String(page));
    params.append('pageSize', String(pageSize));

    const res = await fetch(`${BASE_URL}?${params.toString()}`, {
      headers: tenantHeaders({ 'Accept': 'application/json' })
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`שגיאה בטעינת אירועי מערכת (${res.status})`); }
    return res.json();
  },

  async getStats(unresolvedOnly: boolean): Promise<IncidentStats> {
    const res = await fetch(`${BASE_URL}/stats?unresolvedOnly=${unresolvedOnly}`, {
      headers: tenantHeaders({ 'Accept': 'application/json' })
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`שגיאה בטעינת ספירת התקלות (${res.status})`); }
    return res.json();
  },

  async getOfficeSummaries(): Promise<OfficeIncidentSummary[]> {
    const res = await fetch(`${BASE_URL}/offices`, {
      headers: tenantHeaders({ 'Accept': 'application/json' })
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`שגיאה בטעינת תקלות המשרדים (${res.status})`); }
    return res.json();
  },

  async getByOffice(tenantId: string, page: number, pageSize: number): Promise<PagedResult<SystemIncident>> {
    const res = await fetch(`${BASE_URL}/offices/${encodeURIComponent(tenantId)}?page=${page}&pageSize=${pageSize}`, {
      headers: tenantHeaders({ 'Accept': 'application/json' })
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`שגיאה בטעינת תקלות המשרד (${res.status})`); }
    return res.json();
  },

  async getNewCount(): Promise<{ newCount: number }> {
    const res = await fetch(`${BASE_URL}/new-count`, {
      headers: tenantHeaders({ 'Accept': 'application/json' })
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`שגיאה בטעינת ספירת תקריות חדשות (${res.status})`); }
    return res.json();
  },

  async getOfficesOpenCount(): Promise<{ newCount: number }> {
    const res = await fetch(`${BASE_URL}/offices-open-count`, {
      headers: tenantHeaders({ 'Accept': 'application/json' })
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`שגיאה בטעינת ספירת תקריות פתוחות (${res.status})`); }
    return res.json();
  },

  // לא נוגע ב-DB בכלל בצד השרת - עובד גם כשבסיס הנתונים לגמרי לא זמין,
  // כל עוד יש טוקן תקף (אימות JWT לא דורש DB)
  async getDbOutageLog(): Promise<DbOutageEntry[]> {
    const res = await fetch(`${BASE_URL}/db-outage-log`, {
      headers: tenantHeaders({ 'Accept': 'application/json' })
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`שגיאה בטעינת יומן זמינות בסיס הנתונים (${res.status})`); }
    return res.json();
  },

  async getById(id: number): Promise<SystemIncident> {
    const res = await fetch(`${BASE_URL}/${id}`, {
      headers: tenantHeaders({ 'Accept': 'application/json' })
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`אירוע #${id} לא נמצא (${res.status})`); }
    return res.json();
  },

  async create(dto: CreateIncidentDto): Promise<{ message: string }> {
    const res = await fetch(`${BASE_URL}/ingest`, {
      method: 'POST',
      headers: tenantHeaders({
        'Content-Type': 'application/json',
        'Accept': 'application/json'
      }, getReportingTenantId()),
      body: JSON.stringify(dto),
    });

    if (!res.ok) {
      throwIfSessionExpired(res);
      const errorData = await res.json().catch(() => null);
      throw new Error(errorData?.message || `כשל בדיווח תקלת מערכת (${res.status})`);
    }

    return res.json();
  },

  async resolve(id: number, resolutionNotes?: string): Promise<void> {
    const res = await fetch(`${BASE_URL}/${id}/resolve`, {
      method: 'PATCH',
      headers: tenantHeaders({ 'Accept': 'application/json', 'Content-Type': 'application/json' }),
      body: JSON.stringify({ resolutionNotes: resolutionNotes || null }),
    });

    if (!res.ok) {
      throwIfSessionExpired(res);
      const errorData = await res.json().catch(() => null);
      throw new Error(errorData?.message || `כשל בסימון פתרון תקלה #${id} (${res.status})`);
    }
  },

  // force=true (כפתור "חקור מחדש") מדלג גם על הדוח השמור בתקרית וגם על
  // מטמון 10 הדקות בשרת - תמיד מריץ ניתוח טרי אמיתי מול ה-AI
  async diagnoseWithAgent(id: number, force = false): Promise<{
    incidentId: number;
    errorCode: string;
    caseNumber: string | null;
    agentReport: string;
    analyzedAt: string;
  }> {
    const res = await fetch(`${BASE_URL}/${id}/diagnose-agent${force ? '?force=true' : ''}`, {
      method: 'POST',
      headers: tenantHeaders({ 'Accept': 'application/json' })
    });

    if (!res.ok) {
      throwIfSessionExpired(res);
      const errorData = await res.json().catch(() => null);
      throw new Error(errorData?.detail || errorData?.message || `כשל בהפעלת סוכן AI עבור אירוע #${id} (${res.status})`);
    }

    return res.json();
  },
};
