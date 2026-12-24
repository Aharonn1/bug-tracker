import type { ClaudeCodeDigestDto } from '../types/aiUpdates.types';
import { AI_TIMEOUT_MS, request } from './apiClient';

export const aiUpdatesService = {
  getLatest(): Promise<ClaudeCodeDigestDto | null> {
    return request('ClaudeCodeUpdates/latest', 'כשל בטעינת עדכוני Claude Code', { emptyOn: [204, 403] });
  },

  async getAll(): Promise<ClaudeCodeDigestDto[]> {
    const all = await request<ClaudeCodeDigestDto[] | null>(
      'ClaudeCodeUpdates/all', 'כשל בטעינת היסטוריית עדכוני Claude Code', { emptyOn: [403] });
    return all ?? [];
  },

  checkNow(): Promise<ClaudeCodeDigestDto> {
    return request('ClaudeCodeUpdates/check-now', 'כשל בבדיקת עדכונים', { method: 'POST', timeoutMs: AI_TIMEOUT_MS });
  },
};
