import { QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';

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
      <RouterProvider router={createMemoryRouter(ROUTES, { initialEntries: [path] })} />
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

  it('says a wrong username or password under the button, and logs in with the right ones', async () => {
    let loggedIn = false;
    const sent: unknown[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string, init?: RequestInit) => {
        const path = url.replace('/api/v1', '');
        if (path === '/auth') return new Response(JSON.stringify({ loggedIn }), { status: 200 });
        if (path === '/login') {
          const body = JSON.parse(String(init?.body));
          sent.push(body);
          loggedIn = body.username === 'xdccgetarr' && body.password === 'test';
          return loggedIn
            ? new Response(null, { status: 204 })
            : new Response(JSON.stringify({ message: 'Incorrect Username or Password' }), { status: 401 });
        }
        return new Response(JSON.stringify({ message: 'not found' }), { status: 404 });
      })
    );
    renderAt('/');
    const username = (await screen.findByLabelText('Username')) as HTMLInputElement;
    const password = screen.getByLabelText('Password') as HTMLInputElement;
    // Sonarr's: no label, the placeholder says it; the username first
    expect(username.placeholder).toBe('Username');
    expect(password.placeholder).toBe('Password');
    expect(username.compareDocumentPosition(password)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
    expect(screen.getByText('SIGN IN TO CONTINUE')).toBeTruthy();

    // not without a username
    fireEvent.change(password, { target: { value: 'test' } });
    fireEvent.click(screen.getByText('Login'));
    expect(sent).toEqual([]);

    fireEvent.change(username, { target: { value: 'admin' } });
    fireEvent.click(screen.getByText('Login'));
    // Sonarr's words: neither is named
    expect((await screen.findByRole('alert')).textContent).toBe('Incorrect Username or Password');
    // below the button
    expect(screen.getByText('Login').compareDocumentPosition(screen.getByRole('alert'))).toBe(
      Node.DOCUMENT_POSITION_FOLLOWING
    );

    fireEvent.change(username, { target: { value: 'xdccgetarr' } });
    fireEvent.click(screen.getByText('Login'));
    expect(await screen.findByLabelText('Search term')).toBeTruthy();
    // Sonarr's Remember Me, checked by default
    expect(sent).toEqual([
      { username: 'admin', password: 'test', rememberMe: true },
      { username: 'xdccgetarr', password: 'test', rememberMe: true },
    ]);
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
    expect(screen.getByText('1d 02:03:00')).toBeTruthy();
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
    expect(screen.getByText('Connected')).toBeTruthy();
  });
});

describe('sidebar', () => {
  const resizeTo = (width: number) =>
    act(() => {
      Object.defineProperty(window, 'innerWidth', { value: width, configurable: true, writable: true });
      window.dispatchEvent(new Event('resize'));
    });
  const nav = () => screen.getByRole('navigation', { name: 'Main navigation' });

  afterEach(() => resizeTo(1024));

  it('opens over the page on a phone, closes again, and comes back on a wide window', async () => {
    resizeTo(390);
    mockApi({ '/auth': { loggedIn: true }, '/system/status': { version: '1', startTime: '2026-12-19T18:00:00Z', uptimeSeconds: 1 } });
    renderAt('/system/status');
    await screen.findByText('Uptime');
    expect(nav().style.transform).toBe('translateX(-220px)');

    fireEvent.click(screen.getByLabelText('Menu'));
    expect(nav().style.transform).toBe('translateX(0px)');
    fireEvent.click(screen.getByLabelText('Close'));
    expect(nav().style.transform).toBe('translateX(-220px)');

    // a click anywhere else closes it too
    fireEvent.click(screen.getByLabelText('Menu'));
    fireEvent.click(screen.getByText('Uptime'));
    expect(nav().style.transform).toBe('translateX(-220px)');

    // wider than a phone: beside the page again, without reloading
    resizeTo(1440);
    expect(nav().style.transform).toBe('');
    expect(screen.queryByLabelText('Close')).toBeNull();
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
        if (path === '/channels?server=a') return new Response('[]', { status: 200 });
        if (init?.method === 'PUT') return new Response(JSON.stringify({ message: 'server busy' }), { status: 400 });
        return new Response('{}', { status: 404 });
      })
    );
    renderAt('/networks/a');
    // the button waits for the server
    await screen.findByText('irc.example.org:6667', { exact: false });
    fireEvent.click(screen.getByTitle('Disable Server'));
    expect(await screen.findByText(/Unable to change the server: server busy/)).toBeTruthy();
  });

  it('goes back to the login page when a change finds the cookie expired', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string, init?: RequestInit) => {
        const path = url.replace('/api/v1', '');
        if (path === '/auth') return new Response(JSON.stringify({ loggedIn: true }), { status: 200 });
        // only the change finds the cookie expired, not the other reads of the page (the sidebar's health too)
        if (path === '/networks' || path === '/channels?server=a' || path === '/health') return new Response('[]', { status: 200 });
        // the UI settings every page reads
        if (path === '/config') return new Response('{}', { status: 200 });
        if (path === '/servers' && init?.method !== 'PUT') {
          return new Response(
            JSON.stringify([{ guid: 'a', name: 'irc.example.org', port: 6667, enabled: true, connected: true, channelCount: 1 }]),
            { status: 200 }
          );
        }
        return new Response(JSON.stringify({ message: 'not logged in' }), { status: 401 });
      })
    );
    renderAt('/networks/a');
    await screen.findByText('irc.example.org:6667', { exact: false });
    fireEvent.click(screen.getByTitle('Disable Server'));
    expect(await screen.findByLabelText('Password')).toBeTruthy();
  });
});
