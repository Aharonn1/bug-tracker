import type { BlockedIpSummary, LoginAttemptSummary } from '../types/loginSecurity.types';
import { request } from './apiClient';

export const loginSecurityService = {
  getAttempts(): Promise<LoginAttemptSummary[]> {
    return request('LoginSecurity/attempts', 'שגיאה בטעינת ניסיונות התחברות');
  },

  getBlockedIps(): Promise<BlockedIpSummary[]> {
    return request('LoginSecurity/blocked-ips', 'שגיאה בטעינת כתובות IP חסומות');
  },

  unblock(ip: string): Promise<void> {
    return request(`LoginSecurity/blocked-ips/${encodeURIComponent(ip)}/unblock`, `כשל בביטול חסימה עבור ${ip}`, { method: 'POST' });
  },

  block(ip: string, durationHours: number): Promise<void> {
    return request(`LoginSecurity/blocked-ips/${encodeURIComponent(ip)}/block`, `כשל בחסימת ${ip}`, {
      method: 'POST',
      body: { durationHours },
    });
  },
};
