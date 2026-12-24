import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { incidentService } from '../api/incidentService';
import type { SystemIncident } from '../types/bug.types';
import { IncidentTraceSection } from './IncidentTraceSection';

const auth = vi.hoisted(() => ({ role: 3 }));
vi.mock('../hooks/useAuth', () => ({ useAuth: () => ({ user: { role: auth.role } }) }));
vi.mock('../api/incidentService', () => ({ incidentService: { getTrace: vi.fn() } }));

const show = (lastTraceId: string | null = 'a'.repeat(32)) =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <IncidentTraceSection incident={{ incidentId: 7, lastTraceId } as SystemIncident} />
    </QueryClientProvider>
  );

describe('IncidentTraceSection', () => {
  beforeEach(() => {
    auth.role = 3;
    vi.mocked(incidentService.getTrace).mockReset();
  });

  it('loads the server steps only when asked', async () => {
    vi.mocked(incidentService.getTrace).mockResolvedValue([
      { at: '2026-12-24T10:00:00.000Z', kind: 'request', title: 'GET api/Bugs', detail: 'HTTP 500', success: false, durationMs: 80 },
      { at: '2026-12-24T10:00:00.030Z', kind: 'database', title: 'BugReportsDb', detail: null, success: true, durationMs: 12 },
    ]);
    show();
    expect(incidentService.getTrace).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button'));

    expect(await screen.findByText('GET api/Bugs')).toBeInTheDocument();
    expect(screen.getByText('בקשה לשרת · נכשל')).toBeInTheDocument();
    expect(screen.getByText('+30ms · 12ms')).toBeInTheDocument();
  });

  it('explains an operation the server has no record of', async () => {
    vi.mocked(incidentService.getTrace).mockResolvedValue([]);
    show();
    fireEvent.click(screen.getByRole('button'));
    expect(await screen.findByText(/לא הגיעה לשרת/)).toBeInTheDocument();
  });

  it('is hidden from office managers and when there is no trace id', () => {
    expect(show(null).container).toBeEmptyDOMElement();
    auth.role = 2;
    expect(show().container).toBeEmptyDOMElement();
  });
});
