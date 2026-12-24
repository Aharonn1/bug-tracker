import type { AcceptInvitationRequest, Invitation } from '../types/auth.types';
import { ApiResponseError, request, send } from './apiClient';

export const invitationService = {
  getPending(): Promise<Invitation[]> {
    return request('Invitations', 'שגיאה בטעינת ההזמנות');
  },

  invite(email: string): Promise<Invitation> {
    return request('Invitations', 'שליחת ההזמנה נכשלה', { method: 'POST', body: { email } });
  },

  cancel(id: number): Promise<void> {
    return request(`Invitations/${id}`, 'ביטול ההזמנה נכשל', { method: 'DELETE' });
  },

  // לא request: מי שמקבל הזמנה עוד לא מחובר, אז 401 לא אומר שההתחברות פגה
  async accept(dto: AcceptInvitationRequest): Promise<void> {
    const { ok, status, data, traceId } = await send('Invitations/accept', { method: 'POST', body: dto });
    if (!ok) {
      throw new ApiResponseError(
        data?.detail || data?.message || `ההצטרפות נכשלה (${status})`, status, 'POST /api/Invitations/accept', traceId);
    }
  },
};
