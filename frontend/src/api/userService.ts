import type { UserSummary } from '../types/auth.types';
import { request } from './apiClient';

export const userService = {
  getAll(): Promise<UserSummary[]> {
    return request('Users', 'שגיאה בטעינת רשימת המשתמשים');
  },

  markIncidentsViewed(): Promise<void> {
    return request('Users/me/incidents-viewed', 'כשל בסימון תקריות כנצפו', { method: 'POST' });
  },

  changePassword(currentPassword: string, newPassword: string): Promise<void> {
    return request('Users/me/change-password', 'שינוי הסיסמה נכשל', {
      method: 'POST',
      body: { currentPassword, newPassword },
    });
  },
};
