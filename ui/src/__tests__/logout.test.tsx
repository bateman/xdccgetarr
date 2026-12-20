import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';

afterEach(() => vi.unstubAllGlobals());

it('shows the login page after logging out', async () => {
  let loggedIn = true;
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string) => {
      const path = url.replace('/api/v1', '');
      if (path === '/logout') {
        loggedIn = false;
        return new Response(null, { status: 204 });
      }
      if (path === '/auth') return new Response(JSON.stringify({ loggedIn }), { status: 200 });
      if (path === '/system/status') {
        return new Response(
          JSON.stringify({ version: '1', startTime: '2026-01-01T00:00:00Z', uptimeSeconds: 1 }),
          { status: 200 }
        );
      }
      return new Response('{}', { status: 404 });
    })
  );
  render(
    <QueryClientProvider client={createQueryClient()}>
      <RouterProvider router={createMemoryRouter(ROUTES, { initialEntries: ['/system/status'] })} />
    </QueryClientProvider>
  );
  await screen.findByText('Uptime');
  fireEvent.click(screen.getByTitle('Log out'));
  expect(await screen.findByLabelText('Password')).toBeTruthy();
});
