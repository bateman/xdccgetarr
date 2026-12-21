import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';

const config = {
  authenticationMethod: 'forms',
  username: 'xdccgetarr',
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

  // a fake XG: the login skipped for this (local) browser until Authentication Required becomes
  // enabled; then only the cookie that PUT /password sets lets it in
  function mockApi({ isDefault = true, environment = [] as string[], confirm = false, failConfig = 0, failPassword = 0, changedElsewhere = false } = {}) {
    let passwordIsDefault = isDefault;
    let confirmed = !confirm;
    let required = 'disabledForLocalAddresses';
    let cookie = false;
    let configFailures = failConfig;
    let passwordFailures = failPassword;
    const calls: Call[] = [];
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      const path = new URL(url, 'http://localhost').pathname.replace('/api/v1', '');
      const method = init?.method ?? 'GET';
      const body = init?.body ? JSON.parse(String(init.body)) : undefined;
      if (method !== 'GET') calls.push({ method, path, body });
      const isIn = cookie || required !== 'enabled';
      if (path === '/auth') {
        return new Response(JSON.stringify({ loggedIn: isIn, loginRequired: !isIn, ...(isIn ? { passwordIsDefault } : {}) }));
      }
      if (!isIn) return new Response(JSON.stringify({ message: 'not logged in' }), { status: 401 });
      if (path === '/health') return new Response('[]');
      if (path === '/config' && method === 'GET') {
        return new Response(JSON.stringify({ ...config, authenticationRequired: required, fromEnvironment: environment }));
      }
      if (path === '/config' && method === 'PUT') {
        if (configFailures > 0) {
          configFailures--;
          return new Response(JSON.stringify({ message: 'Can not write xg.config' }), { status: 500 });
        }
        if (!confirmed && !body.confirm) {
          confirmed = true;
          return new Response(
            JSON.stringify({ message: 'Confirm', confirmationRequired: true, changes: ['Any host: DNS rebinding from any site a browser on your network opens'] }),
            { status: 400 }
          );
        }
        required = body.authenticationRequired ?? required;
        return new Response(JSON.stringify({ ...config, ...body, authenticationRequired: required }));
      }
      if (path === '/password' && method === 'PUT') {
        // another tab changed it, or the 204 of an earlier try was lost
        if (changedElsewhere) {
          passwordIsDefault = false;
          return new Response(JSON.stringify({ message: 'The current password is wrong' }), { status: 400 });
        }
        if (passwordFailures > 0) {
          passwordFailures--;
          return new Response(JSON.stringify({ message: 'Can not write xg.config' }), { status: 500 });
        }
        passwordIsDefault = false;
        cookie = true;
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
    fireEvent.change(within(dialog).getByLabelText('Authentication Required'), { target: { value: 'enabled' } });
    fireEvent.change(within(dialog).getByLabelText('Allowed Hosts'), { target: { value: 'xg, xg.example.com' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    // the password first: its cookie keeps this browser in whatever the requirement becomes
    expect(calls).toEqual([
      { method: 'PUT', path: '/password', body: { currentPassword: 'xgisgreat', newPassword: 'my own', username: 'xdccgetarr' } },
      { method: 'PUT', path: '/config', body: { authenticationRequired: 'enabled', allowedHosts: ['xg', 'xg.example.com'] } },
    ]);
    // in with the new password and the new requirement, not on the login page
    expect(await screen.findByRole('link', { name: 'Status' })).toBeTruthy();
  });

  it('asks before a change that needs a confirmation, as the settings page', async () => {
    const calls = mockApi({ confirm: true });
    renderAt('/');
    const dialog = await screen.findByRole('dialog');
    await within(dialog).findByLabelText('Password Confirmation');
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'my own' } });
    // the login skipped for this local browser; Enabled locks it out but for the new cookie
    fireEvent.change(within(dialog).getByLabelText('Authentication Required'), { target: { value: 'enabled' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));

    // the password is saved, the window stays for the confirmation
    expect(await within(dialog).findByText(/DNS rebinding/)).toBeTruthy();
    expect(screen.getByRole('dialog')).toBeTruthy();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save Anyway' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls.map((c) => [c.path, c.body?.confirm])).toEqual([
      ['/password', undefined],
      ['/config', undefined],
      ['/config', true],
    ]);
    // the new cookie keeps it in under Enabled, no login page
    expect(await screen.findByRole('link', { name: 'Search' })).toBeTruthy();
    expect(screen.queryByPlaceholderText('Password')).toBeNull();
  });

  it('retries only the settings once the password is saved', async () => {
    const calls = mockApi({ failConfig: 1 });
    renderAt('/');
    const dialog = await screen.findByRole('dialog');
    await within(dialog).findByLabelText('Password Confirmation');
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Allowed Hosts'), { target: { value: 'xg' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByText('Can not write xg.config')).toBeTruthy();
    expect(screen.getByRole('dialog')).toBeTruthy();
    // the saved password is not kept in the page
    expect((within(dialog).getByLabelText('Password') as HTMLInputElement).value).toBe('');
    expect((within(dialog).getByLabelText('Password Confirmation') as HTMLInputElement).value).toBe('');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls.map((c) => c.path)).toEqual(['/password', '/config', '/config']);
  });

  it('stays while the password is not saved, and a retry saves it', async () => {
    const calls = mockApi({ failPassword: 1 });
    renderAt('/');
    const dialog = await screen.findByRole('dialog');
    await within(dialog).findByLabelText('Password Confirmation');
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Allowed Hosts'), { target: { value: 'xg' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByText('Can not write xg.config')).toBeTruthy();
    // nothing else saved, still the default
    expect(calls.map((c) => c.path)).toEqual(['/password']);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls.map((c) => c.path)).toEqual(['/password', '/password', '/config']);
  });

  it('goes when the password was changed elsewhere', async () => {
    const calls = mockApi({ changedElsewhere: true });
    renderAt('/');
    const dialog = await screen.findByRole('dialog');
    await within(dialog).findByLabelText('Password Confirmation');
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'my own' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls.map((c) => c.path)).toEqual(['/password']);
  });

  it('sets the username with the password, without a colon', async () => {
    const calls = mockApi();
    renderAt('/');
    const dialog = await screen.findByRole('dialog');
    // XG's default, as XG answers it
    const username = (await within(dialog).findByLabelText('Username')) as HTMLInputElement;
    expect(username.value).toBe('xdccgetarr');
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'my own' } });

    fireEvent.change(username, { target: { value: '' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(within(dialog).getByText('Enter a new username')).toBeTruthy();
    fireEvent.change(username, { target: { value: 'me:you' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(within(dialog).getByText("Must not contain ':'")).toBeTruthy();
    expect(calls).toEqual([]);

    fireEvent.change(username, { target: { value: 'me' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls).toEqual([{ method: 'PUT', path: '/password', body: { currentPassword: 'xgisgreat', newPassword: 'my own', username: 'me' } }]);
  });

  it('keeps what the environment sets read-only', async () => {
    const calls = mockApi({ environment: ['authenticationRequired', 'allowedHosts', 'username'] });
    renderAt('/');
    const dialog = await screen.findByRole('dialog');
    await within(dialog).findByLabelText('Password Confirmation');
    expect((within(dialog).getByLabelText('Authentication Required') as HTMLSelectElement).disabled).toBe(true);
    expect(within(dialog).getByText('Set by XG__AUTH__REQUIRED in the environment')).toBeTruthy();
    expect((within(dialog).getByLabelText('Username') as HTMLInputElement).readOnly).toBe(true);
    expect(within(dialog).getByText('Set by XG__AUTH__USERNAME in the environment')).toBeTruthy();
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'my own' } });
    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'my own' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls.map((c) => c.path)).toEqual(['/password']);
    // not XG's to change: no username sent
    expect(calls[0].body).toEqual({ currentPassword: 'xgisgreat', newPassword: 'my own' });
  });

  it('never shows with a password of your own', async () => {
    mockApi({ isDefault: false });
    renderAt('/system/status');
    expect(await screen.findByRole('link', { name: 'Status' })).toBeTruthy();
    expect(screen.queryByRole('dialog')).toBeNull();
  });
});
