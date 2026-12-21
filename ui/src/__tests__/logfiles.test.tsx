import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';

describe('Log Files', () => {
  afterEach(() => vi.unstubAllGlobals());

  function mockApi() {
    let files = [
      { filename: 'xg.txt', lastWriteTime: '2026-12-21T07:34:43Z', size: 120 },
      { filename: 'xg.1.txt', lastWriteTime: '2026-12-20T23:59:12Z', size: 80 },
    ];
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      const parsed = new URL(url, 'http://localhost');
      const method = init?.method ?? 'GET';
      if (parsed.pathname === '/api/v1/auth') return new Response(JSON.stringify({ loggedIn: true }));
      if (parsed.pathname === '/api/v1/health') return new Response('[]');
      if (parsed.pathname === '/api/v1/system/status') {
        return new Response(JSON.stringify({ version: '4.0.0.0', appData: '/config/.config/XG/' }));
      }
      if (parsed.pathname === '/api/v1/log/file' && method === 'GET') return new Response(JSON.stringify(files));
      if (parsed.pathname === '/api/v1/log/file' && method === 'DELETE') {
        files = [];
        return new Response(null, { status: 204 });
      }
      if (parsed.pathname === '/api/v1/log/file/xg.txt') return new Response('a line\n');
      return new Response(JSON.stringify({ message: 'not found' }), { status: 404 });
    });
    vi.stubGlobal('fetch', fetchMock);
    return fetchMock;
  }

  function renderAt(path: string) {
    const router = createMemoryRouter(ROUTES, { initialEntries: [path] });
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={router} />
      </QueryClientProvider>
    );
    return router;
  }

  it('lists the files, where they are, and clears them', async () => {
    const fetchMock = mockApi();
    renderAt('/system/logs/files');

    expect(await screen.findByText('xg.txt')).toBeTruthy();
    expect(screen.getByText('xg.1.txt')).toBeTruthy();
    expect(await screen.findByText('Log files are located in: /config/.config/XG/logs')).toBeTruthy();
    expect(screen.getAllByText('Download')).toHaveLength(2);

    fireEvent.click(screen.getByRole('button', { name: 'Clear' }));
    expect(await screen.findByText('No log files')).toBeTruthy();
    expect(fetchMock.mock.calls.some(([url, init]) => String(url).endsWith('/log/file') && init?.method === 'DELETE')).toBe(true);
  });

  it('downloads a file with the API header, behind the login', async () => {
    const fetchMock = mockApi();
    const createObjectURL = vi.fn(() => 'blob:xg');
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() }));
    renderAt('/system/logs/files');

    await screen.findByText('xg.txt');
    fireEvent.click(screen.getAllByText('Download')[0]);

    await waitFor(() => expect(createObjectURL).toHaveBeenCalled());
    const [, init] = fetchMock.mock.calls.find(([url]) => String(url).endsWith('/log/file/xg.txt'))!;
    expect((init?.headers as Record<string, string>)['X-Requested-With']).toBe('XDCCGetarr');
  });

  it('is in the System menu', async () => {
    mockApi();
    renderAt('/system/logs/files');
    expect(await screen.findByRole('link', { name: 'Log Files' })).toBeTruthy();
  });
});
