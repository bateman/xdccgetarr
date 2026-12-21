import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';

describe('System Backup', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.useRealTimers();
  });

  const scheduled = {
    id: 11,
    name: 'xg_backup_v4.0.0.0_2026.12.21_07.25.30.zip',
    path: '/system/backup/11/file',
    type: 'scheduled',
    size: 1_482_311,
    time: '2026-12-21T06:25:30Z',
  };

  function mockApi({ restoreError, afterRestart = 'new start', statusDown = false }: { restoreError?: string; afterRestart?: 'new start' | 'login'; statusDown?: boolean } = {}) {
    let backups = [scheduled];
    let startTime = '2026-12-21T06:25:00Z';
    let restarted = false;
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      const parsed = new URL(url, 'http://localhost');
      const method = init?.method ?? 'GET';
      const path = parsed.pathname.replace('/api/v1', '');
      if (path === '/auth') return new Response(JSON.stringify({ loggedIn: true }));
      if (path === '/health') return new Response('[]');
      if (path === '/system/status') {
        if (statusDown) return new Response('bad gateway', { status: 502 });
        // with the Forms login XG makes a new salt at start: the cookie of before is no longer known
        if (restarted && afterRestart === 'login') return new Response(JSON.stringify({ message: 'Not logged in' }), { status: 401 });
        return new Response(JSON.stringify({ version: '4.0.0.0', startTime }));
      }
      if (path === '/system/backup' && method === 'GET') return new Response(JSON.stringify(backups));
      if (path === '/system/backup' && method === 'POST') {
        const backup = { ...scheduled, id: 12, name: 'xg_backup_v4.0.0.0_2026.12.21_08.00.00.zip', type: 'manual', path: '/system/backup/12/file' };
        backups = [backup, ...backups];
        return new Response(JSON.stringify(backup), { status: 201 });
      }
      if (path === '/system/backup/11' && method === 'DELETE') {
        backups = [];
        return new Response(null, { status: 204 });
      }
      if (path === '/system/backup/11/file') {
        const password = decodeURIComponent((init?.headers as Record<string, string>)['X-XG-Password'] ?? '');
        if (password !== 'xgisgreat') {
          return new Response(JSON.stringify({ message: 'The password is wrong', passwordRequired: true }), { status: 401 });
        }
        return new Response('zip');
      }
      if (path.startsWith('/system/backup/restore/')) {
        const password =
          path.endsWith('/upload')
            ? decodeURIComponent((init?.headers as Record<string, string>)['X-XG-Password'] ?? '')
            : (JSON.parse(String(init?.body ?? '{}')) as { password?: string }).password;
        if (password !== 'xgisgreat') {
          return new Response(JSON.stringify({ message: 'The password is wrong', passwordRequired: true }), { status: 401 });
        }
        if (restoreError) return new Response(JSON.stringify({ message: restoreError }), { status: 400 });
        // XG restarts with a new start time
        startTime = '2026-12-21T08:01:00Z';
        restarted = true;
        return new Response(JSON.stringify({ restartRequired: true }));
      }
      return new Response(JSON.stringify({ message: 'not found' }), { status: 404 });
    });
    vi.stubGlobal('fetch', fetchMock);
    return fetchMock;
  }

  function renderAt(path: string) {
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={createMemoryRouter(ROUTES, { initialEntries: [path] })} />
      </QueryClientProvider>
    );
  }

  const typePassword = (dialog: HTMLElement, password = 'xgisgreat') =>
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: password } });

  const calls = (fetchMock: ReturnType<typeof mockApi>, method: string, path: string) =>
    fetchMock.mock.calls.filter(([url, init]) => String(url).endsWith(path) && (init?.method ?? 'GET') === method);

  it('lists the backups, makes one, deletes one', async () => {
    const fetchMock = mockApi();
    renderAt('/system/backup');

    expect(await screen.findByText(scheduled.name)).toBeTruthy();
    expect(screen.getByText('1.4 MiB')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Backup' })).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Backup Now' }));
    expect(await screen.findByText('xg_backup_v4.0.0.0_2026.12.21_08.00.00.zip')).toBeTruthy();
    expect(calls(fetchMock, 'POST', '/system/backup')).toHaveLength(1);

    fireEvent.click(screen.getByRole('button', { name: `Delete backup ${scheduled.name}` }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await waitFor(() => expect(screen.queryByText(scheduled.name)).toBeNull());
    expect(calls(fetchMock, 'DELETE', '/system/backup/11')).toHaveLength(1);
  });

  it('downloads a backup after it asks for the web password', async () => {
    const fetchMock = mockApi();
    const createObjectURL = vi.fn(() => 'blob:xg');
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() }));
    renderAt('/system/backup');

    fireEvent.click(await screen.findByText(scheduled.name));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText(`Would you like to download the backup '${scheduled.name}'?`)).toBeTruthy();
    // nothing is fetched before the password
    expect(calls(fetchMock, 'GET', '/system/backup/11/file')).toHaveLength(0);
    expect(within(dialog).getByRole('button', { name: 'Download' }).hasAttribute('disabled')).toBe(true);
    expect(within(dialog).getByLabelText('Password').getAttribute('autocomplete')).toBe('current-password');

    // a wrong password: said in the modal, the browser stays logged in
    typePassword(dialog, 'pass wörd');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Download' }));
    expect(await within(dialog).findByText('The password is wrong')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Backup' })).toBeTruthy();
    expect(createObjectURL).not.toHaveBeenCalled();
    const [url, init] = calls(fetchMock, 'GET', '/system/backup/11/file')[0];
    const headers = init?.headers as Record<string, string>;
    // percent-encoded, never in the query; the header of the API too
    expect(headers['X-XG-Password']).toBe('pass%20w%C3%B6rd');
    expect(headers['X-Requested-With']).toBe('XDCCGetarr');
    expect(String(url)).not.toContain('?');

    typePassword(dialog);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Download' }));
    await waitFor(() => expect(createObjectURL).toHaveBeenCalled());
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls(fetchMock, 'GET', '/system/backup/11/file')).toHaveLength(2);
  });

  it('restores a backup, waits for the restart and reloads', async () => {
    const fetchMock = mockApi();
    const reload = vi.fn();
    vi.stubGlobal('location', { ...window.location, reload });
    renderAt('/system/backup');

    fireEvent.click(await screen.findByRole('button', { name: `Restore backup ${scheduled.name}` }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText(`Would you like to restore the backup '${scheduled.name}'?`)).toBeTruthy();
    // the web password every time
    expect(within(dialog).getByRole('button', { name: 'Restore' }).hasAttribute('disabled')).toBe(true);
    expect(within(dialog).getByLabelText('Password').getAttribute('autocomplete')).toBe('current-password');
    typePassword(dialog);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Restore' }));

    await waitFor(() => expect(calls(fetchMock, 'POST', '/system/backup/restore/11')).toHaveLength(1));
    await waitFor(() => expect(reload).toHaveBeenCalled(), { timeout: 5000 });
  });

  it('reloads when XG is back and asks for the login again', async () => {
    const fetchMock = mockApi({ afterRestart: 'login' });
    const reload = vi.fn();
    vi.stubGlobal('location', { ...window.location, reload });
    renderAt('/system/backup');

    fireEvent.click(await screen.findByRole('button', { name: `Restore backup ${scheduled.name}` }));
    const dialog = await screen.findByRole('dialog');
    typePassword(dialog);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Restore' }));

    await waitFor(() => expect(calls(fetchMock, 'POST', '/system/backup/restore/11')).toHaveLength(1));
    await waitFor(() => expect(reload).toHaveBeenCalled(), { timeout: 5000 });
  });

  it('restores nothing when XG does not answer first', async () => {
    const fetchMock = mockApi({ statusDown: true });
    const reload = vi.fn();
    vi.stubGlobal('location', { ...window.location, reload });
    renderAt('/system/backup');

    fireEvent.click(await screen.findByRole('button', { name: `Restore backup ${scheduled.name}` }));
    const dialog = await screen.findByRole('dialog');
    typePassword(dialog);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Restore' }));

    expect(await within(dialog).findByText(/XG did not answer, nothing was restored/)).toBeTruthy();
    expect(calls(fetchMock, 'POST', '/system/backup/restore/11')).toHaveLength(0);
    expect(reload).not.toHaveBeenCalled();
  });

  it('uploads a zip and shows why it was refused', async () => {
    const fetchMock = mockApi({ restoreError: 'It is no zip file: End of Central Directory record could not be found.' });
    renderAt('/system/backup');

    fireEvent.click(await screen.findByRole('button', { name: 'Restore Backup' }));
    const dialog = await screen.findByRole('dialog');
    const restoreButton = within(dialog).getByRole('button', { name: 'Restore' });
    expect(restoreButton.hasAttribute('disabled')).toBe(true);

    const zip = new File(['not a zip'], 'backup.zip', { type: 'application/zip' });
    fireEvent.change(within(dialog).getByLabelText('Backup to restore'), { target: { files: [zip] } });
    typePassword(dialog, 'pass wörd');
    fireEvent.click(restoreButton);

    // a wrong password: said in the modal, the browser stays logged in
    expect(await within(dialog).findByText('The password is wrong')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Backup' })).toBeTruthy();
    const [, init] = calls(fetchMock, 'POST', '/system/backup/restore/upload')[0];
    expect((init?.headers as Record<string, string>)['Content-Type']).toBe('application/zip');
    // percent-encoded, never in the query
    expect((init?.headers as Record<string, string>)['X-XG-Password']).toBe('pass%20w%C3%B6rd');
    expect(calls(fetchMock, 'POST', '/system/backup/restore/upload')[0][0]).not.toContain('?');
    expect(init?.body).toBe(zip);

    typePassword(dialog);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Restore' }));
    expect(await within(dialog).findByText(/It is no zip file/)).toBeTruthy();
  });
});
