import type { ClaudeCodeDigestDto } from '../types/aiUpdates.types';
import { API_BASE_URL, tenantHeaders } from '../config';
import { throwIfSessionExpired } from './sessionGuard';

const BASE_URL = `${API_BASE_URL}/api/ClaudeCodeUpdates`;

export const aiUpdatesService = {
  async getLatest(): Promise<ClaudeCodeDigestDto | null> {
    const res = await fetch(`${BASE_URL}/latest`, {
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (res.status === 204 || res.status === 403) return null;
    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`כשל בטעינת עדכוני Claude Code (${res.status})`); }
    return res.json();
  },

  async getAll(): Promise<ClaudeCodeDigestDto[]> {
    const res = await fetch(`${BASE_URL}/all`, {
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (res.status === 403) return [];
    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`כשל בטעינת היסטוריית עדכוני Claude Code (${res.status})`); }
    return res.json();
  },

  async checkNow(): Promise<ClaudeCodeDigestDto> {
    const res = await fetch(`${BASE_URL}/check-now`, {
      method: 'POST',
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`כשל בבדיקת עדכונים (${res.status})`); }
    return res.json();
  },
};
