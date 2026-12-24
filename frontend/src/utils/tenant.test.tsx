import { act, renderHook } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { authService } from '../api/authService';
import { AuthProvider, useAuth } from '../hooks/useAuth';
import { reportSilentError } from './errorReporting';

let sent: { path: string; tenant: string }[];
const credentials = { email: 'a@b.c', password: 'x' };

beforeEach(() => {
  localStorage.clear();
  sent = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit) => {
    sent.push({
      path: url.split('/api/')[1],
      tenant: (init.headers as Record<string, string>)['X-Tenant-Id'],
    });
    return new Response(JSON.stringify({ token: 't', user: { id: 1, role: 1, tenantId: 'cohen-gold-law' } }));
  }));
});

afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
});

const queryClient = new QueryClient();
const wrapper = ({ children }: { children: ReactNode }) => (
  <QueryClientProvider client={queryClient}>
    <AuthProvider>{children}</AuthProvider>
  </QueryClientProvider>
);

const lastTenant = () => sent[sent.length - 1].tenant;

describe('tenant sent by the browser', () => {
  it('does not record a fault from a new computer under the main office', async () => {
    await reportSilentError('CLIENT_UNHANDLED_ERROR', 'boom');
    expect(sent).toEqual([{ path: 'Incidents/ingest', tenant: 'unidentified-tenant' }]);
  });

  it('uses the office of the signed-in user, also after sign-out', async () => {
    const { result } = renderHook(() => useAuth(), { wrapper });
    await act(() => result.current.login(credentials));
    await reportSilentError('CLIENT_UNHANDLED_ERROR', 'boom');
    expect(lastTenant()).toBe('cohen-gold-law');

    act(() => result.current.logout());
    await reportSilentError('CLIENT_UNHANDLED_ERROR', 'boom');
    expect(lastTenant()).toBe('cohen-gold-law');
  });

  it('does not register a new user into the office remembered on the computer', async () => {
    const { result } = renderHook(() => useAuth(), { wrapper });
    await act(() => result.current.login(credentials));

    await authService.register({ fullName: 'a', ...credentials });
    expect(lastTenant()).toBe('default-tenant');
  });
});
