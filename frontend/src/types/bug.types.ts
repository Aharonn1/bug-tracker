import type { UserRole } from './auth.types';

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

// הערכים תואמים בכוונה ל-enum IncidentSeverity בבקאנד (byte, מתחיל מ-1) - ה-DTO
// שנשלח ליצירת באג נשמר תחת אותו enum בפועל
export const BugPriority = {
  Low: 1,
  Medium: 2,
  High: 3,
  Critical: 4,
} as const;

export type BugPriority = (typeof BugPriority)[keyof typeof BugPriority];

// הערכים תואמים בכוונה ל-enum IncidentStatus בבקאנד (byte, מתחיל מ-1) - הבאג
// נשמר בפועל תחת אותו enum, אז שליחת ערך שלא תואם נשמרת/מוצגת לא נכון
export const BugStatus = {
  New: 1,
  UnderInvestigation: 2,
  RootCauseIdentified: 3,
  RemediationPendingApproval: 4,
  Remediated: 5,
  Closed: 6,
} as const;

export type BugStatus = (typeof BugStatus)[keyof typeof BugStatus];

export interface BugReport {
  id: number;
  title: string;
  description: string;
  systemModule: string;
  priority: BugPriority;
  status: BugStatus;
  createdAt: string;
  resolvedAt: string | null;
  reportedByUserId: number | null;
  reportedByUserName: string | null;
}

export interface CreateBugDto {
  title: string;
  description: string;
  systemModule: string;
  priority: BugPriority;
  // מזהה הדיווח: שליחה חוזרת עם אותו מזהה לא יוצרת באג נוסף
  clientRequestId: string;
}

// תואם ל-enum IncidentSeverity בבקאנד - ראו הערה מעל BugPriority
export const IncidentSeverity = {
  Low: 1,
  Medium: 2,
  High: 3,
  Critical: 4,
} as const;

export type IncidentSeverity = (typeof IncidentSeverity)[keyof typeof IncidentSeverity];

export const SubsystemType = {
  NetHaMishpat: 'NetHaMishpat',
  EcaGov: 'EcaGov',
  DocumentEngine: 'DocumentEngine',
  CoreBanking: 'CoreBanking',
  WebClient: 'WebClient',
} as const;

export type SubsystemType = (typeof SubsystemType)[keyof typeof SubsystemType];

export interface IncidentReporter {
  userId: number;
  userName: string;
  role: UserRole;
  occurrenceCount: number;
  lastSeenAt: string;
}

export interface SystemIncident {
  incidentId: number;
  tenantId: string;
  errorCode: string;
  category: string;
  subsystem: SubsystemType | string;
  severity: IncidentSeverity;
  hebrewDescription: string;
  caseNumber: string | null;
  externalReferenceId: string | null;
  clientStationId: string | null;
  userId: string | null;
  errorMessage: string;
  resolutionPlaybook: string | null;
  isResolved: boolean;
  occurrencesCount: number;
  createdAt: string;
  lastSeenAt: string;
  // זמן היצירה, או הזמן שבו התקלה חזרה אחרי שסומנה כפתורה
  lastOpenedAt: string;
  resolvedAt: string | null;
  resolutionNotes: string | null;
  rawPayload: string | null;
  stackTrace: string | null;
  codeLocationFilePath: string | null;
  codeLocationLine: number | null;
  // "main", או commit sha שהיה חי בפועל כשהתקרית נוצרה (ראו
  // IncidentService.ResolveCodeLocationRef בבקאנד) - מקור האמת היחיד
  // לבניית קישור GitHub, לא לבנות "main" בעצמנו כאן
  codeLocationRef: string;
  // דוח ה-AI *האחרון* שנוצר לתקרית הזו - גם מהרצה אוטומטית (AZURE_PLATFORM_ISSUE
  // חדשה) וגם מלחיצה ידנית על "חקור" (ראו useAgentDiagnosis.ts). null רק אם
  // מעולם לא נחקרה - כשהוא קיים, "חקור" מציג אותו מיד בלי לשלם שוב ל-AI
  autoRcaReport: string | null;
  autoRcaReportGeneratedAt: string | null;
  // הזינוק האחרון בכמות הדיווחים שעליו נשלחה התראה
  lastSpikeAt: string | null;
  // מזהה המעקב של ההופעה האחרונה שהגיעה עם מזהה
  lastTraceId: string | null;
  reportedByUsers: IncidentReporter[];
}

// ספירות על כל התקלות בשרת, לא רק על העמוד שנטען
export interface IncidentStats {
  openCount: number;
  openCriticalCount: number;
  severityCounts: Partial<Record<IncidentSeverity, number>>;
  // 14 הימים האחרונים. day הוא YYYY-MM-DD לפי UTC
  daily: { day: string; count: number }[];
}

// אותה תקלה שפתוחה ופעילה ביממה האחרונה בכמה משרדים
export interface CrossOfficeFault {
  errorCode: string;
  hebrewDescription: string;
  errorMessage: string;
  severity: IncidentSeverity;
  latestIncidentId: number;
  occurrencesCount: number;
  firstSeenAt: string;
  lastSeenAt: string;
  tenantIds: string[];
}

export interface OfficeIncidentSummary {
  tenantId: string;
  totalCount: number;
  openCount: number;
  severityCounts: Partial<Record<IncidentSeverity, number>>;
}

export interface IncidentFilters {
  unresolvedOnly: boolean;
  severity: IncidentSeverity | null;
  // YYYY-MM-DD לפי UTC
  createdOn: string | null;
}

export interface DbOutageEntry {
  occurredAt: string;
  exceptionType: string;
  message: string;
  requestPath: string;
}

export interface CreateIncidentDto {
  tenantId: string;
  errorCode: string;
  caseNumber?: string | null;
  externalReferenceId?: string | null;
  clientStationId?: string | null;
  userId?: string | null;
  errorMessage: string;
  stackTrace?: string | null;
  codeLocationFilePath?: string | null;
  codeLocationLine?: number | null;
  rawPayload?: string | null;
  traceId?: string | null;
}

// שלב אחד במעקב אחרי פעולה בשרת
export interface TraceEvent {
  at: string;
  kind: 'request' | 'database' | 'dependency' | 'exception' | 'log';
  title: string;
  detail: string | null;
  success: boolean;
  durationMs: number | null;
}
