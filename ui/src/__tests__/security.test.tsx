import { QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';
import { allowedHostError, allowedHostsError, hostNameError, hostNamesError, isNetwork, networksError, parseNetworks } from 'Settings/networks';

afterEach(() => vi.unstubAllGlobals());

describe('networks', () => {
  it('are a list of CIDR networks or addresses', () => {
    expect(parseNetworks(' 10.0.0.0/8, 192.168.0.0/16;fd00::/8\n::1 ')).toEqual(['10.0.0.0/8', '192.168.0.0/16', 'fd00::/8', '::1']);
    expect(parseNetworks('')).toEqual([]);
    for (const good of ['10.0.0.0/8', '192.168.1.5', '0.0.0.0/0', 'fd00::/8', '::1', '::ffff:10.0.0.0/104', 'fe80::/10']) {
      expect(isNetwork(good)).toBe(true);
    }
    for (const bad of ['10.0.0/8', '256.0.0.0/8', '10.0.0.0/33', '10.0.0.0/', '::1/129', 'example.org', '10.0.0.0/8/8', 'fe80:::1']) {
      expect(isNetwork(bad)).toBe(false);
    }
    expect(networksError(['10.0.0.0/8', 'nope'])).toBe('Not a network like 192.168.0.0/16 or fd00::/8: nope');
    expect(networksError(['10.0.0.0/8'])).toBeUndefined();
  });
});

describe('trusted host names', () => {
  it('are exact names with a dot, no address, port or wildcard', () => {
    for (const good of ['xg.home.lan', 'NAS.local', 'xg.home.lan.', 'a-1.b2.example', `${'a'.repeat(63)}.lan`]) {
      expect(hostNameError(good)).toBeUndefined();
    }
    for (const bad of ['*.home.lan', '*', 'xg.home.lan:8080', 'http://xg.home.lan', 'xg..lan', '-xg.lan', 'xg-.lan', 'xg_1.lan', `${'a'.repeat(64)}.lan`, '::1']) {
      expect(hostNameError(bad)).toBe(`Not a host name like xg.home.lan: ${bad}`);
    }
    expect(hostNameError('192.168.1.10')).toBe('An address skips the login already: 192.168.1.10');
    expect(hostNameError('nas')).toBe('A name without dots or localhost skips the login already: nas');
    expect(hostNameError('xg.localhost')).toBe('A name without dots or localhost skips the login already: xg.localhost');
    expect(hostNamesError(['xg.home.lan', 'nas.local'])).toBeUndefined();
    expect(hostNamesError(['xg.home.lan', 'x:1'])).toBe('Not a host name like xg.home.lan: x:1');
    expect(hostNamesError(Array.from({ length: 21 }, (_, i) => `h${i}.lan`))).toBe('At most 20 names');
  });
});

describe('allowed hosts', () => {
  it('are names with or without dots and addresses, no port or wildcard', () => {
    for (const good of ['xg', 'localhost', 'gluetun', 'xg.home.local', 'XG.Home.Local.', '192.168.1.10', '::1', '[::1]', 'fd00::1']) {
      expect(allowedHostError(good)).toBeUndefined();
    }
    for (const bad of ['xg:5556', '*.home.lan', 'http://xg', '10.0.0', 'xg..lan', '-xg', '10.0.0.0/8', '[xg]']) {
      expect(allowedHostError(bad)).toBe(`Not a host name like xg or xg.home.lan, or an IP address: ${bad}`);
    }
    expect(allowedHostsError(Array.from({ length: 51 }, (_, i) => `h${i}`))).toBe('At most 50 hosts');
    expect(allowedHostsError(['xg', 'localhost'])).toBeUndefined();
  });
});

describe('the logout', () => {
  function renderWithAuth(auth: Record<string, unknown>) {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        const path = url.replace('/api/v1', '');
        if (path === '/auth') return new Response(JSON.stringify(auth), { status: 200 });
        if (path === '/system/status') {
          return new Response(JSON.stringify({ version: '1', startTime: '2026-01-01T00:00:00Z', uptimeSeconds: 1 }), { status: 200 });
        }
        return new Response('{}', { status: 404 });
      })
    );
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={createMemoryRouter(ROUTES, { initialEntries: ['/system/status'] })} />
      </QueryClientProvider>
    );
  }

  it('is there for the login page', async () => {
    renderWithAuth({ loggedIn: true, authenticationMethod: 'forms', loginRequired: true });
    await screen.findByText('Uptime');
    expect(screen.getByTitle('Log out')).toBeTruthy();
  });

  it.each([
    ['Basic', { loggedIn: true, authenticationMethod: 'basic', loginRequired: false }],
    ['External', { loggedIn: true, authenticationMethod: 'external', loginRequired: false }],
    ['a trusted network', { loggedIn: true, authenticationMethod: 'forms', loginRequired: false }],
  ])('is not there for %s', async (_name, auth) => {
    renderWithAuth(auth);
    await screen.findByText('Uptime');
    expect(screen.queryByTitle('Log out')).toBeNull();
  });
});
