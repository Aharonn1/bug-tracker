import type { BugReport, CreateBugDto, PagedResult } from '../types/bug.types';
import { BugStatus } from '../types/bug.types';
import { request } from './apiClient';

export const bugService = {
  getAll(status?: BugStatus, page = 1, pageSize = 50): Promise<PagedResult<BugReport>> {
    const params = new URLSearchParams();
    if (status !== undefined) params.append('status', String(status));
    params.append('page', String(page));
    params.append('pageSize', String(pageSize));

    return request(`Bugs?${params.toString()}`, 'שגיאה בטעינת באגים');
  },

  getById(id: number): Promise<BugReport> {
    return request(`Bugs/${id}`, `באג #${id} לא נמצא`);
  },

  create(dto: CreateBugDto): Promise<BugReport> {
    return request('Bugs', 'כשל ביצירת באג חדש', { method: 'POST', body: dto });
  },

  updateStatus(id: number, status: BugStatus): Promise<BugReport> {
    return request(`Bugs/${id}/status`, `כשל בעדכון סטטוס באג #${id}`, { method: 'PATCH', body: { status } });
  },

  delete(id: number): Promise<void> {
    return request(`Bugs/${id}`, `כשל במחיקת באג #${id}`, { method: 'DELETE' });
  },
};
