import { SessionExpiredError } from './SessionExpiredError';

// נקרא ב-AuthProvider כדי לנתק אוטומטית ולהציג הודעה כשטוקן פג
export const SESSION_EXPIRED_EVENT = 'bugtracker:session-expired';

// נקרא מ-apiClient.request (לא מ-authService, ששם 401 פירושו "סיסמה שגויה"
// ולא "session פג") כשהתשובה היא שגיאה. אם זו 401, משדר אירוע גלובלי
// (ה-AuthProvider מאזין ומנתק את המשתמש בחזרה למסך login) וזורק שגיאה
// ייעודית במקום השגיאה הגנרית
export function throwIfSessionExpired(status: number): void {
  if (status === 401) {
    window.dispatchEvent(new Event(SESSION_EXPIRED_EVENT));
    throw new SessionExpiredError();
  }
}
