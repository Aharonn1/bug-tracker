import { DEFAULT_TENANT_ID, getLastTenantId } from './utils/tenant';

export const API_BASE_URL = import.meta.env.VITE_API_BASE_URL || 'http://localhost:5279';

export const AUTH_TOKEN_STORAGE_KEY = 'bugtracker.authToken';

// מקור יחיד לכתובת ה-repo - היה כתוב ישירות בתוך IncidentDetailsModal.tsx,
// אין שום סיבה שזה לא יהיה כאן עם שאר הכתובות. הערה: יש עותק נפרד (בהכרח -
// זה קוד C#, לא ניתן לשתף קבוע JS) גם ב-RcaAgentService.cs בבקאנד - אם ה-repo
// אי-פעם יעבור (ארגון/שם אחר), צריך לעדכן בשני המקומות
export const GITHUB_REPO_URL = 'https://github.com/Aharonn1/bug-tracker';

// tenantId - המשרד שנשלח ב-X-Tenant-Id. השרת מסתמך עליו רק בבקשה בלי טוקן;
// אחרי התחברות הוא לוקח את המשרד מהטוקן החתום
export function tenantHeaders(
  extra: HeadersInit = {},
  tenantId: string = getLastTenantId() ?? DEFAULT_TENANT_ID,
): HeadersInit {
  const token = localStorage.getItem(AUTH_TOKEN_STORAGE_KEY);

  return {
    ...extra,
    'X-Tenant-Id': tenantId,
    ...(token ? { Authorization: `Bearer ${token}` } : {}),
  };
}
