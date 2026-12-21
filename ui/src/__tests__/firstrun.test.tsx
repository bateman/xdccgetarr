import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';

const config = {
  authenticationMethod: 'forms',
  authenticationRequired: 'enabled',
  trustedNetworks: [],
  allowedHosts: [],
  fromEnvironment: [] as string[],
  fileHandlers: [],
};

interface Call {
  method: string;
  path: string;
  body?: Record<string, unknown>;
}

describe('Authentication Required at first start', () => {
  afterEach(() => vi.unstubAllGlobals());

  function mockApi({ isDefault = true, environment = [] as string[], confirm = false } = {}) {
    let passwordIsDefault = isDefault;
    let confirmed = !confirm;
    const calls: Call[] = [];
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      const path = new URL(url, 'http://localhost').pathname.replace('/api/v1', '');
      const method = init?.method ?? 'GET';
      const body = init?.body ? JSON.parse(String(init.body)) : undefined;
      if (method !== 'GET') calls.push({ method, path, body });
      if (path === '/auth') return new Response(JSON.stringify({ loggedIn: true, loginRequired: false, passwordIsDefault }));
      if (path === '/health') return new Response('[]');
      if (path === '/config' && method === 'GET') return new Response(JSON.stringify({ ...config, fromEnvironment: environment }));
      if (path === '/config' && method === 'PUT') {
        if (!confirmed && !body.confirm) {
          confirmed = true;
          return new Response(
            JSON.stringify({ message: 'Confirm', confirmationRequired: true, changes: ['Any host: DNS rebinding from any site a browser on your network opens'] }),
            { status: 400 }
          );
        }
        return new Response(JSON.stringify({ ...config, ...body }));
      }
      if (path === '/password' && method === 'PUT') {
        passwordIsDefault = false;
        return new Response(null, { status: 204 });
      }
      return new Response(JSON.stringify([]));
    });
    vi.stubGlobal('fetch', fetchMock);
    return calls;
  }

  function renderAt(path: string) {
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={createMemoryRouter(ROUTES, { initialEntries: [path] })} />
      </QueryClientProvider>
    );
  }

  it('asks for a password of your own, cannot be closed, and saves the settings then the password', async () => {
    const calls = mockApi();
    renderAt('/system/status');

    const dialog = await screen.findByRole('dialog');
    await within(dialog).findByLabelText('Password Confirmation');
    expect(within(dialog).getByText('Authentication Required', { selector: 'div' })).toBeTruthy();
    expect(within(dialog).queryByLabelText('Close')).toBeNull();
    fireEvent.keyDown(window, { key: 'Escape' });
    expect(screen.getByRole('dialog')).toBeTruthy();

    // nothing saved without a password, nor with the default, nor without its confirmation
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(within(dialog).getByText('Enter a new password')).toBeTruthy();
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'xgisgreat' } });
    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'xgisgreat' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(within(dialog).getByText('Not the password every XG starts with')).toBeTruthy();
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'my own' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(within(dialog).getByText('Confirm new password')).toBeTruthy();
    expect(calls).toEqual([]);

    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Authentication Required'), { target: { value: 'disabledForLocalAddresses' } });
    fireEvent.change(within(dialog).getByLabelText('Allowed Hosts'), { target: { value: 'xg, xg.example.com' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls).toEqual([
      { method: 'PUT', path: '/config', body: { authenticationRequired: 'disabledForLocalAddresses', allowedHosts: ['xg', 'xg.example.com'] } },
      { method: 'PUT', path: '/password', body: { currentPassword: 'xgisgreat', newPassword: 'my own' } },
    ]);
  });

  it('asks before a change that needs a confirmation, as the settings page', async () => {
    const calls = mockApi({ confirm: true });
    renderAt('/');
    const dialog = await screen.findByRole('dialog');
    await within(dialog).findByLabelText('Password Confirmation');
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Authentication Required'), { target: { value: 'disabledForLocalAddresses' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByText(/DNS rebinding/)).toBeTruthy();
    expect(calls.filter((c) => c.path === '/password')).toEqual([]);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save Anyway' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls.map((c) => [c.path, c.body?.confirm])).toEqual([
      ['/config', undefined],
      ['/config', true],
      ['/password', undefined],
    ]);
  });

  it('keeps what the environment sets read-only', async () => {
    const calls = mockApi({ environment: ['authenticationRequired', 'allowedHosts'] });
    renderAt('/');
    const dialog = await screen.findByRole('dialog');
    await within(dialog).findByLabelText('Password Confirmation');
    expect((within(dialog).getByLabelText('Authentication Required') as HTMLSelectElement).disabled).toBe(true);
    expect(within(dialog).getByText('Set by XG__AUTH__REQUIRED in the environment')).toBeTruthy();
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'my own' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls.map((c) => c.path)).toEqual(['/password']);
  });

  it('never shows with a password of your own', async () => {
    mockApi({ isDefault: false });
    renderAt('/system/status');
    expect(await screen.findByRole('link', { name: 'Status' })).toBeTruthy();
    expect(screen.queryByRole('dialog')).toBeNull();
  });
});
