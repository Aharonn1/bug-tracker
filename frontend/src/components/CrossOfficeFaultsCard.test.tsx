import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { incidentService } from '../api/incidentService';
import { CrossOfficeFaultsCard } from './CrossOfficeFaultsCard';

const auth = vi.hoisted(() => ({ role: 3 }));
vi.mock('../hooks/useAuth', () => ({ useAuth: () => ({ user: { role: auth.role } }) }));
vi.mock('../api/incidentService', () => ({ incidentService: { getCrossOffice: vi.fn() } }));

const show = () =>
  render(
    <QueryClientProvider client={new QueryClient()}>
      <CrossOfficeFaultsCard />
    </QueryClientProvider>
  );

describe('CrossOfficeFaultsCard', () => {
  beforeEach(() => {
    auth.role = 3;
    vi.mocked(incidentService.getCrossOffice).mockReset();
  });

  it('shows one entry with all the offices', async () => {
    vi.mocked(incidentService.getCrossOffice).mockResolvedValue([{
      errorCode: 'X', hebrewDescription: 'קריאה לשרת נכשלה', errorMessage: 'm', severity: 3, latestIncidentId: 1,
      occurrencesCount: 12, firstSeenAt: '2026-12-24T10:00:00Z', lastSeenAt: '2026-12-24T11:00:00Z',
      tenantIds: ['ben-ami-legal', 'b', 'c', 'd', 'e', 'f', 'g', 'h'],
    }]);
    show();
    expect(await screen.findByText('8 משרדים')).toBeInTheDocument();
    expect(screen.getByText(/בן-עמי משפטי · b .* ועוד 2/)).toBeInTheDocument();
  });

  it('never asks for other offices data for an office manager', () => {
    auth.role = 2;
    expect(show().container).toBeEmptyDOMElement();
    expect(incidentService.getCrossOffice).not.toHaveBeenCalled();
  });
});
