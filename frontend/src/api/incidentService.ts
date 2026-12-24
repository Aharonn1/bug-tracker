import type { CreateIncidentDto, CrossOfficeFault, DbOutageEntry, IncidentFilters, IncidentStats, OfficeIncidentSummary, PagedResult, SystemIncident, TraceEvent } from "../types/bug.types";
import { getReportingTenantId } from '../utils/tenant';
import { AI_TIMEOUT_MS, request } from './apiClient';

export const incidentService = {
  getAll({ unresolvedOnly, severity, createdOn }: Partial<IncidentFilters>, page = 1, pageSize = 50): Promise<PagedResult<SystemIncident>> {
    const params = new URLSearchParams();
    if (unresolvedOnly) params.append('unresolvedOnly', 'true');
    if (severity) params.append('severity', String(severity));
    if (createdOn) params.append('createdOn', createdOn);
    params.append('page', String(page));
    params.append('pageSize', String(pageSize));

    return request(`Incidents?${params.toString()}`, 'שגיאה בטעינת אירועי מערכת');
  },

  getStats(unresolvedOnly: boolean): Promise<IncidentStats> {
    return request(`Incidents/stats?unresolvedOnly=${unresolvedOnly}`, 'שגיאה בטעינת ספירת התקלות');
  },

  getOfficeSummaries(): Promise<OfficeIncidentSummary[]> {
    return request('Incidents/offices', 'שגיאה בטעינת תקלות המשרדים');
  },

  getCrossOffice(): Promise<CrossOfficeFault[]> {
    return request('Incidents/cross-office', 'שגיאה בטעינת תקלות משותפות לכמה משרדים');
  },

  getByOffice(tenantId: string, page: number, pageSize: number): Promise<PagedResult<SystemIncident>> {
    return request(
      `Incidents/offices/${encodeURIComponent(tenantId)}?page=${page}&pageSize=${pageSize}`,
      'שגיאה בטעינת תקלות המשרד');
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

  // null = לתקלה אין מזהה מעקב, או ש-Azure Monitor לא מוגדר בשרת
  getTrace(id: number): Promise<TraceEvent[] | null> {
    return request(`Incidents/${id}/trace`, 'שגיאה בטעינת המעקב מהשרת', { emptyOn: [204] });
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
