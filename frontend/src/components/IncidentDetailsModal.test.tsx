import { render, screen } from '@testing-library/react';
import { expect, it, vi } from 'vitest';
import type { SystemIncident } from '../types/bug.types';
import { IncidentDetailsModal } from './IncidentDetailsModal';

vi.mock('./IncidentTraceSection', () => ({ IncidentTraceSection: () => null }));

const show = (tenantId: string, rawPayload = '{"clientIp":"203.0.113.7"}') =>
  render(
    <IncidentDetailsModal
      incident={{ incidentId: 1, tenantId, rawPayload, reportedByUsers: [] } as unknown as SystemIncident}
      onClose={() => {}}
    />
  );

it('shows the sender address of a test office report', () => {
  show('test-office-007');
  expect(screen.getByText('203.0.113.7')).toBeInTheDocument();
});

it('does not show an address that a real office report claims', () => {
  show('cohen-gold-law');
  expect(screen.queryByText('203.0.113.7')).not.toBeInTheDocument();
});

it('names the offices hit by a provider fault', () => {
  show('default-tenant', '{"affectedOffices":["cohen-gold-law","unknown-office"],"checkedOffices":3}');
  expect(screen.getByText(/unknown-office/)).not.toHaveTextContent('cohen-gold-law');
  expect(screen.getByText(/2 מתוך 3/)).toBeInTheDocument();
});
