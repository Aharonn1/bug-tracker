import type { AcceptInvitationRequest, Invitation } from '../types/auth.types';
import { API_BASE_URL, tenantHeaders } from '../config';
import { throwIfSessionExpired } from './sessionGuard';

const BASE_URL = `${API_BASE_URL}/api/Invitations`;
const JSON_HEADERS = { 'Content-Type': 'application/json', 'Accept': 'application/json' };

async function errorFrom(res: Response, fallback: string): Promise<Error> {
  const body = await res.json().catch(() => null);
  return new Error(body?.detail || body?.message || `${fallback} (${res.status})`);
}

export const invitationService = {
  async getPending(): Promise<Invitation[]> {
    const res = await fetch(BASE_URL, { headers: tenantHeaders({ 'Accept': 'application/json' }) });
    if (!res.ok) { throwIfSessionExpired(res); throw await errorFrom(res, 'שגיאה בטעינת ההזמנות'); }
    return res.json();
  },

  async invite(email: string): Promise<Invitation> {
    const res = await fetch(BASE_URL, {
      method: 'POST',
      headers: tenantHeaders(JSON_HEADERS),
      body: JSON.stringify({ email }),
    });
    if (!res.ok) { throwIfSessionExpired(res); throw await errorFrom(res, 'שליחת ההזמנה נכשלה'); }
    return res.json();
  },

  async cancel(id: number): Promise<void> {
    const res = await fetch(`${BASE_URL}/${id}`, { method: 'DELETE', headers: tenantHeaders() });
    if (!res.ok) { throwIfSessionExpired(res); throw await errorFrom(res, 'ביטול ההזמנה נכשל'); }
  },

  // בלי throwIfSessionExpired - מי שמקבל הזמנה עוד לא מחובר
  async accept(dto: AcceptInvitationRequest): Promise<void> {
    const res = await fetch(`${BASE_URL}/accept`, {
      method: 'POST',
      headers: tenantHeaders(JSON_HEADERS),
      body: JSON.stringify(dto),
    });
    if (!res.ok) throw await errorFrom(res, 'ההצטרפות נכשלה');
  },
};
