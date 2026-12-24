import type { AuthResponse, LoginRequest } from '../types/auth.types';
import { ApiConnectivityError } from './ApiConnectivityError';
import { send } from './apiClient';

// לא request: לפני התחברות 401 פירושו "סיסמה שגויה", לא "ההתחברות פגה"
async function postAuth<T>(path: string, body: unknown, failureMessage: string): Promise<T> {
  const { status, ok, data, traceId } = await send(`Auth/${path}`, { method: 'POST', body });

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
