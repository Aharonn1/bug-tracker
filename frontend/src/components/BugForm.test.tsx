import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { BugForm } from './BugForm';

let sentIds: string[];
let failing: boolean;

beforeEach(() => {
  sentIds = [];
  failing = true;
  vi.stubGlobal('alert', vi.fn());
  vi.stubGlobal('fetch', vi.fn(async (_url: string, init: RequestInit) => {
    if (init.method !== 'POST') return new Response(JSON.stringify({ items: [], totalCount: 0 }));
    sentIds.push(JSON.parse(init.body as string).clientRequestId);
    if (failing) return new Response(null, { status: 503 });
    return new Response(JSON.stringify({ id: 1 }));
  }));
  render(<QueryClientProvider client={new QueryClient()}><BugForm /></QueryClientProvider>);
});
afterEach(() => vi.unstubAllGlobals());

async function submit(title: string) {
  const count = sentIds.length;
  fireEvent.change(screen.getByLabelText('כותרת התקלה'), { target: { value: title } });
  fireEvent.change(screen.getByLabelText('פירוט טכני והודעת שגיאה'), { target: { value: 'פירוט' } });
  fireEvent.click(screen.getByRole('button'));
  await waitFor(() => expect(sentIds.length).toBe(count + 1));
  await waitFor(() => expect(screen.getByRole<HTMLButtonElement>('button').disabled).toBe(false));
}

it('keeps the same id when a failed report is sent again, and only then', async () => {
  await submit('א');
  await submit('א');
  expect(sentIds[1]).toBe(sentIds[0]);

  await submit('ב');
  expect(sentIds[2]).not.toBe(sentIds[0]);

  failing = false;
  await submit('ב');
  await submit('ב');
  expect(sentIds[3]).toBe(sentIds[2]);
  expect(sentIds[4]).not.toBe(sentIds[3]);
});
