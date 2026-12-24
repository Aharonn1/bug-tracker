import type { CreateIncidentDto, DbOutageEntry, PagedResult, SystemIncident } from "../types/bug.types";
import { getReportingTenantId } from '../utils/tenant';
import { AI_TIMEOUT_MS, request } from './apiClient';

export const incidentService = {
  getAll(unresolvedOnly?: boolean, subsystem?: string, page = 1, pageSize = 50): Promise<PagedResult<SystemIncident>> {
    const params = new URLSearchParams();
    if (unresolvedOnly) params.append('unresolvedOnly', 'true');
    if (subsystem) params.append('subsystem', subsystem);
    params.append('page', String(page));
    params.append('pageSize', String(pageSize));

    return request(`Incidents?${params.toString()}`, 'שגיאה בטעינת אירועי מערכת');
  },

  getNewCount(): Promise<{ newCount: number }> {
    return request('Incidents/new-count', 'שגיאה בטעינת ספירת תקריות חדשות');
  },

  getOfficesOpenCount(): Promise<{ newCount: number }> {
    return request('Incidents/offices-open-count', 'שגיאה בטעינת ספירת תקריות פתוחות');
  },

  // לא נוגע ב-DB בכלל בצד השרת - עובד גם כשבסיס הנתונים לגמרי לא זמין,
  // כל עוד יש טוקן תקף (אימות JWT לא דורש DB)
  getDbOutageLog(): Promise<DbOutageEntry[]> {
    return request('Incidents/db-outage-log', 'שגיאה בטעינת יומן זמינות בסיס הנתונים');
  },

  getById(id: number): Promise<SystemIncident> {
    return request(`Incidents/${id}`, `אירוע #${id} לא נמצא`);
  },

  create(dto: CreateIncidentDto): Promise<{ message: string }> {
    return request('Incidents/ingest', 'כשל בדיווח תקלת מערכת', {
      method: 'POST',
      body: dto,
      tenantId: getReportingTenantId(),
    });
  },

  resolve(id: number, resolutionNotes?: string): Promise<void> {
    return request(`Incidents/${id}/resolve`, `כשל בסימון פתרון תקלה #${id}`, {
      method: 'PATCH',
      body: { resolutionNotes: resolutionNotes || null },
    });
  },

  // force=true (כפתור "חקור מחדש") מדלג גם על הדוח השמור בתקרית וגם על
  // מטמון 10 הדקות בשרת - תמיד מריץ ניתוח טרי אמיתי מול ה-AI
  diagnoseWithAgent(id: number, force = false): Promise<{
    incidentId: number;
    errorCode: string;
    caseNumber: string | null;
    agentReport: string;
    analyzedAt: string;
  }> {
    return request(`Incidents/${id}/diagnose-agent${force ? '?force=true' : ''}`, `כשל בהפעלת סוכן AI עבור אירוע #${id}`, {
      method: 'POST',
      timeoutMs: AI_TIMEOUT_MS,
    });
  },
};
