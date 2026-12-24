import type { AuthResponse, LoginRequest, RegisterRequest } from '../types/auth.types';
import { DEFAULT_TENANT_ID } from '../utils/tenant';
import { ApiConnectivityError } from './ApiConnectivityError';
import { send } from './apiClient';

// לא request: לפני התחברות 401 פירושו "סיסמה שגויה", לא "ההתחברות פגה"
async function postAuth<T>(path: string, body: unknown, failureMessage: string, tenantId?: string): Promise<T> {
  const { status, ok, data, traceId } = await send(`Auth/${path}`, { method: 'POST', body, tenantId });

  if (status >= 500) {
    throw new ApiConnectivityError('השרת אינו זמין כרגע (תקלת תשתית/ענן) - נסה שוב בעוד מספר דקות', traceId);
  }
  // השרת מחזיר ProblemDetails, וההסבר למשתמש (חשבון נעול, אימייל בכמה
  // משרדים) נמצא ב-detail
  if (!ok) throw new Error(data?.detail || data?.message || failureMessage);

  return data as T;
}

export const authService = {
  login(dto: LoginRequest): Promise<AuthResponse> {
    return postAuth('login', dto, 'אימייל או סיסמה שגויים');
  },

  // לא המשרד האחרון שזכור בדפדפן: נרשם חדש לא שייך אליו רק כי עובד שלו
  // התחבר פעם באותו מחשב
  register(dto: RegisterRequest): Promise<AuthResponse> {
    return postAuth('register', dto, 'כשל בהרשמה למערכת', DEFAULT_TENANT_ID);
  },

  // תמיד "מצליח" מבחינת ה-UI, בין אם האימייל קיים ובין אם לא - תואם את
  // ההתנהגות של השרת (ראו AuthService.ForgotPasswordAsync), לא חושף למי
  // שמנסה לנחש אילו כתובות רשומות במערכת
  forgotPassword(email: string): Promise<void> {
    return postAuth('forgot-password', { email }, 'הבקשה נכשלה - נסה שוב');
  },

  resetPassword(token: string, newPassword: string): Promise<void> {
    return postAuth('reset-password', { token, newPassword }, 'איפוס הסיסמה נכשל');
  },
};
