import { act, render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { AUTH_TOKEN_STORAGE_KEY } from '../config';
import { AuthProvider, useAuth } from './useAuth';
import { useIncidents } from './useIncidents';

let auth: ReturnType<typeof useAuth>;
let signedInAs: string;

const Incidents = () => <p>{useIncidents().incidents.map((i) => i.errorMessage).join()}</p>;
const Screen = () => {
  auth = useAuth();
  return auth.user ? <Incidents /> : <p>login</p>;
};

const renderApp = () =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { staleTime: 30_000 } } })}>
      <AuthProvider><Screen /></AuthProvider>
    </QueryClientProvider>,
  );

const signIn = async (name: string) => {
  signedInAs = name;
  await act(() => auth.login({ email: name, password: 'x' }));
};

beforeEach(() => {
  localStorage.clear();
  vi.stubGlobal('fetch', vi.fn(async (url: string) => new Response(JSON.stringify(
    url.includes('/login')
      ? { token: signedInAs, user: { id: 1, role: 1, tenantId: signedInAs } }
      : { items: [{ incidentId: 1, errorMessage: `incident of ${signedInAs}` }], totalCount: 1 },
  ))));
});

afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
});

it('does not show one user the data of the previous user in the same tab', async () => {
  renderApp();
  await signIn('office-a');
  await screen.findByText('incident of office-a');

  act(() => auth.logout());
  await signIn('office-b');

  expect(screen.queryByText('incident of office-a')).not.toBeInTheDocument();
  expect(await screen.findByText('incident of office-b')).toBeInTheDocument();
});

it('keeps the user signed in after the page is reopened', async () => {
  const first = renderApp();
  await signIn('office-a');
  first.unmount();

  renderApp();
  expect(auth.user?.tenantId).toBe('office-a');
  expect(localStorage.getItem(AUTH_TOKEN_STORAGE_KEY)).toBe('office-a');
});

it('shows the reason the server gives when sign-in is refused', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ detail: 'הסבר מהשרת' }), { status: 409 })));
  renderApp();

  await expect(signIn('office-a')).rejects.toThrow('הסבר מהשרת');
});
