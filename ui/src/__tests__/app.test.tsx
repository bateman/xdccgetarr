import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppRoutes, createQueryClient } from 'App/App';
import { formatUptime } from 'System/StatusPage';

function mockApi(routes: Record<string, unknown>) {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string) => {
      const path = url.replace('/api/v1', '');
      if (!(path in routes)) {
        return new Response(JSON.stringify({ message: 'not found' }), { status: 404 });
      }
      return new Response(JSON.stringify(routes[path]), { status: 200 });
    })
  );
}

function renderAt(path: string) {
  return render(
    <QueryClientProvider client={createQueryClient()}>
      <MemoryRouter initialEntries={[path]}>
        <AppRoutes />
      </MemoryRouter>
    </QueryClientProvider>
  );
}

afterEach(() => vi.unstubAllGlobals());

describe('AppRoutes', () => {
  it('shows the login page when not logged in', async () => {
    mockApi({ '/auth': { loggedIn: false } });
    renderAt('/system/status');
    expect(await screen.findByLabelText('Password')).toBeTruthy();
  });

  it('shows the status page when logged in', async () => {
    mockApi({
      '/auth': { loggedIn: true },
      '/system/status': {
        version: '3.3.3.2',
        startTime: '2026-12-19T18:00:00Z',
        uptimeSeconds: 93780,
      },
    });
    renderAt('/system/status');
    expect(await screen.findByText('3.3.3.2')).toBeTruthy();
    expect(screen.getByText('1d 2h 3m')).toBeTruthy();
    expect(screen.getByText('Networks')).toBeTruthy();
  });

  it('lists the servers on the networks page', async () => {
    mockApi({
      '/auth': { loggedIn: true },
      '/servers': [
        { guid: 'a', name: 'irc.example.org', port: 6667, enabled: true, connected: true, channelCount: 3 },
      ],
    });
    renderAt('/networks');
    expect(await screen.findByText('irc.example.org')).toBeTruthy();
    expect(screen.getByTitle('Connected')).toBeTruthy();
  });
});

describe('formatUptime', () => {
  it('formats hours and days', () => {
    expect(formatUptime(3660)).toBe('1h 1m');
    expect(formatUptime(86400)).toBe('1d 0h 0m');
  });
});

describe('serverStatus', () => {
  it('tells disabled, connected and failing servers apart', async () => {
    const { serverStatus } = await import('Network/NetworksPage');
    const server = { guid: 'a', name: 'x', port: 6667, channelCount: 0 };
    expect(serverStatus({ ...server, enabled: false, connected: false }).title).toBe('Disabled');
    expect(serverStatus({ ...server, enabled: true, connected: true }).title).toBe('Connected');
    expect(
      serverStatus({ ...server, enabled: true, connected: false, errorCode: 'connectionRefused' }).title
    ).toBe('Not connected: connectionRefused');
  });
});

describe('changes', () => {
  it('shows why a change failed', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string, init?: RequestInit) => {
        const path = url.replace('/api/v1', '');
        if (path === '/auth') return new Response(JSON.stringify({ loggedIn: true }), { status: 200 });
        if (path === '/servers') {
          return new Response(
            JSON.stringify([{ guid: 'a', name: 'irc.example.org', port: 6667, enabled: true, connected: true, channelCount: 1 }]),
            { status: 200 }
          );
        }
        if (init?.method === 'PUT') return new Response(JSON.stringify({ message: 'server busy' }), { status: 400 });
        return new Response('{}', { status: 404 });
      })
    );
    renderAt('/networks');
    fireEvent.click(await screen.findByTitle('Enabled: click to disable'));
    expect(await screen.findByText(/Could not change the server: server busy/)).toBeTruthy();
  });

  it('goes back to the login page when a change finds the cookie expired', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string, init?: RequestInit) => {
        const path = url.replace('/api/v1', '');
        if (path === '/auth') return new Response(JSON.stringify({ loggedIn: true }), { status: 200 });
        // only the change finds the cookie expired, not the other reads of the page
        if (path === '/networks') return new Response('[]', { status: 200 });
        if (path === '/servers' && init?.method !== 'PUT') {
          return new Response(
            JSON.stringify([{ guid: 'a', name: 'irc.example.org', port: 6667, enabled: true, connected: true, channelCount: 1 }]),
            { status: 200 }
          );
        }
        return new Response(JSON.stringify({ message: 'not logged in' }), { status: 401 });
      })
    );
    renderAt('/networks');
    fireEvent.click(await screen.findByTitle('Enabled: click to disable'));
    expect(await screen.findByLabelText('Password')).toBeTruthy();
  });
});
