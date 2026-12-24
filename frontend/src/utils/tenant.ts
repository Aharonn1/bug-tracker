export const DEFAULT_TENANT_ID = 'default-tenant';

// תקלה לפני התחברות, במחשב שאף אחד עוד לא התחבר בו: אין דרך לדעת מאיזה משרד
// היא הגיעה. מזהה נפרד, כדי שלא תיראה כמו תקלה של המשרד הראשי
export const UNIDENTIFIED_TENANT_ID = 'unidentified-tenant';

const LAST_TENANT_STORAGE_KEY = 'bugtracker.lastTenantId';

// המשרד של מי שהתחבר לאחרונה בדפדפן הזה. נשמר בכוונה גם אחרי התנתקות, כדי
// שגם תקלה במסך ההתחברות תשויך למשרד הנכון. זה מזהה משרד בלבד, לא פרטי משתמש
export function getLastTenantId(): string | null {
  try {
    return localStorage.getItem(LAST_TENANT_STORAGE_KEY);
  } catch {
    return null;
  }
}

export function rememberTenantId(tenantId: string | undefined): void {
  if (!tenantId) return;
  try {
    localStorage.setItem(LAST_TENANT_STORAGE_KEY, tenantId);
  } catch {
    // localStorage לא זמין - דיווחים לפני התחברות יירשמו כ"משרד לא מזוהה"
  }
}

export function getReportingTenantId(): string {
  return getLastTenantId() ?? UNIDENTIFIED_TENANT_ID;
}
