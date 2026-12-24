import { fireEvent, render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { TeamPage } from './TeamPage';

const invitation = { id: 7, email: 'dana@cohen-law.co.il', createdAt: '2026-12-23T00:00:00Z', expiresAt: '2026-12-30T00:00:00Z' };
let pending: typeof invitation[];
let inviteResponse: () => Response;

const renderPage = () =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <TeamPage />
    </QueryClientProvider>,
  );

const inviteDana = () => {
  fireEvent.change(screen.getByLabelText('כתובת המייל של העובד/ת'), { target: { value: invitation.email } });
  fireEvent.click(screen.getByRole('button', { name: 'שלח הזמנה' }));
};

beforeEach(() => {
  pending = [];
  inviteResponse = () => { pending = [invitation]; return Response.json(invitation, { status: 201 }); };
  vi.stubGlobal('fetch', vi.fn(async (_url: string, init?: RequestInit) => {
    if (init?.method === 'POST') return inviteResponse();
    if (init?.method === 'DELETE') { pending = []; return new Response(null, { status: 204 }); }
    return Response.json(pending);
  }));
});

afterEach(() => vi.unstubAllGlobals());

it('sends an invitation, lists it and cancels it', async () => {
  renderPage();
  await screen.findByText('אין כרגע הזמנות פתוחות');

  inviteDana();
  expect(await screen.findByRole('status')).toHaveTextContent('ההזמנה נשלחה אל dana@cohen-law.co.il');

  fireEvent.click(await screen.findByRole('button', { name: 'בטל הזמנה: dana@cohen-law.co.il' }));
  expect(await screen.findByText('אין כרגע הזמנות פתוחות')).toBeInTheDocument();
});

it('shows why an address cannot be invited', async () => {
  inviteResponse = () => Response.json({ detail: 'אי אפשר להזמין את הכתובת הזו למשרד שלך' }, { status: 409 });
  renderPage();

  inviteDana();
  expect(await screen.findByRole('alert')).toHaveTextContent('אי אפשר להזמין את הכתובת הזו למשרד שלך');
});
