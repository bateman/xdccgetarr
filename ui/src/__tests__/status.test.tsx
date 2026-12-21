import { QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, within } from '@testing-library/react';
import React from 'react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppRoutes, createQueryClient } from 'App/App';
import { diskUsageKind } from 'System/Status/DiskSpace';
import StartTime from 'System/Status/StartTime';

const status = {
  version: '3.3.3.2',
  startTime: '2026-12-19T18:00:00Z',
  uptimeSeconds: 93780,
  runtime: '.NET 10.0.1',
  appData: '/config/.config/XG/',
  isNetCore: true,
  runtimeVersion: '10.0.1',
  runtimeName: '.NET',
  isDocker: true,
  isContainerized: true,
  databaseType: 'sqLite',
  databaseVersion: '3.50.4',
  migrationVersion: 1,
  startupPath: '/app',
};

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

const nav = () => screen.getByRole('navigation', { name: 'Main navigation' });

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('StatusPage', () => {
  it('lists the health problems, each with a link to the page that fixes it', async () => {
    mockApi({
      '/auth': { loggedIn: true },
      '/system/status': status,
      '/health': [
        { source: 'ServerCheck', type: 'error', message: 'No server is connected: irc.test' },
        { source: 'ApiKeyCheck', type: 'warning', message: 'No API key is enabled' },
      ],
      '/diskspace': [],
    });
    renderAt('/system/status');

    const row = (await screen.findByText('No server is connected: irc.test')).closest('tr')!;
    expect(within(row).getByTitle('Error')).toBeTruthy();
    expect(within(row).getByRole('link', { name: 'Networks' }).getAttribute('href')).toBe('/networks');

    const keys = screen.getByText('No API key is enabled').closest('tr')!;
    expect(within(keys).getByTitle('Warning')).toBeTruthy();
    expect(within(keys).getByRole('link', { name: 'API Keys' }).getAttribute('href')).toBe('/settings/apikeys');

    // the badge on System › Status: two problems, one of them an error
    const badge = within(nav()).getByLabelText('2 health issues');
    expect(badge.textContent).toBe('2');
    expect(badge.className).toContain('danger');
  });

  it('shows a notice as information, with a badge of its kind', async () => {
    const message = 'A password reset token is configured. Remove the XG__AUTH__RESETTOKEN environment variable once you no longer need it';
    mockApi({
      '/auth': { loggedIn: true },
      '/system/status': status,
      '/health': [{ source: 'PasswordResetTokenCheck', type: 'notice', message }],
      '/diskspace': [],
    });
    renderAt('/system/status');

    const row = (await screen.findByText(message)).closest('tr')!;
    const icon = within(row).getByTitle('Notice').querySelector('svg')!;
    expect(icon.getAttribute('class')).toContain('info');
    const badge = within(nav()).getByLabelText('1 health issue');
    expect(badge.className).toContain('info');
  });

  it('says so when nothing is wrong, and shows no badge', async () => {
    mockApi({ '/auth': { loggedIn: true }, '/system/status': status, '/health': [], '/diskspace': [] });
    renderAt('/system/status');

    expect(await screen.findByText('No issues with your configuration')).toBeTruthy();
    expect(within(nav()).queryByLabelText(/health issue/)).toBeNull();
  });

  it('shows the badge on System while its pages are folded', async () => {
    mockApi({
      '/auth': { loggedIn: true },
      '/servers': [],
      '/health': [{ source: 'ApiKeyCheck', type: 'warning', message: 'No API key is enabled' }],
    });
    renderAt('/networks');

    const sidebar = await screen.findByRole('navigation', { name: 'Main navigation' });
    const badge = await within(sidebar).findByLabelText('1 health issue');
    expect(badge.className).toContain('warning');
    expect(badge.closest('a')!.textContent).toContain('System');
    expect(within(nav()).queryByText('Status')).toBeNull();
  });

  it('lists the disk space of the folders, and why a folder has none', async () => {
    mockApi({
      '/auth': { loggedIn: true },
      '/system/status': status,
      '/health': [],
      '/diskspace': [
        { path: '/downloads/', label: 'Download Folder', freeSpace: 1024 ** 4, totalSpace: 4 * 1024 ** 4 },
        { path: '/temp/', label: 'Temporary Folder', freeSpace: null, totalSpace: null, error: 'The folder does not exist' },
      ],
    });
    renderAt('/system/status');

    const row = (await screen.findByText('/downloads/ (Download Folder)')).closest('tr')!;
    expect(within(row).getByText('1 TiB')).toBeTruthy();
    expect(within(row).getByText('4 TiB')).toBeTruthy();
    expect(within(row).getByTitle('75.0% used')).toBeTruthy();

    const missing = screen.getByText('/temp/ (Temporary Folder)').closest('tr')!;
    expect(within(missing).getByText('The folder does not exist')).toBeTruthy();
  });

  it('lists About as Sonarr does, with Docker Yes or No', async () => {
    const about = async () => {
      const list = (await screen.findByText('Database Migration')).closest('dl')!;
      return Array.from(list.querySelectorAll('dt')).map((dt) => [dt.textContent, dt.nextElementSibling!.textContent]);
    };

    mockApi({ '/auth': { loggedIn: true }, '/system/status': status, '/health': [], '/diskspace': [] });
    const { unmount } = renderAt('/system/status');
    const rows = await about();
    expect(rows.map(([title]) => title)).toEqual([
      'Version',
      '.NET',
      'Docker',
      'Database',
      'Database Migration',
      'AppData Directory',
      'Startup Directory',
      'Uptime',
    ]);
    expect(rows.slice(0, 7)).toEqual([
      ['Version', '3.3.3.2'],
      ['.NET', 'Yes (10.0.1)'],
      ['Docker', 'Yes'],
      ['Database', 'Sqlite 3.50.4'],
      ['Database Migration', '1'],
      ['AppData Directory', '/config/.config/XG'],
      ['Startup Directory', '/app'],
    ]);
    unmount();

    mockApi({
      '/auth': { loggedIn: true },
      '/system/status': { ...status, isDocker: false, isContainerized: false },
      '/health': [],
      '/diskspace': [],
    });
    renderAt('/system/status');
    expect((await about())[2]).toEqual(['Docker', 'No']);
  });

  it('shows why the status could not be loaded', async () => {
    mockApi({ '/auth': { loggedIn: true }, '/health': [], '/diskspace': [] });
    renderAt('/system/status');

    expect(await screen.findByText('Unable to load the status: not found')).toBeTruthy();
    expect(screen.getByText('Unable to load the status: not found').className).toContain('danger');
    // More Info does not need XG
    expect(screen.getByRole('link', { name: 'github.com/bateman/xdccgetarr/issues' }).getAttribute('href')).toBe(
      'https://github.com/bateman/xdccgetarr/issues'
    );
  });
});

describe('diskUsageKind', () => {
  it('warns above 80% used and is a danger above 90%', () => {
    expect(diskUsageKind(80)).toBe('primary');
    expect(diskUsageKind(80.1)).toBe('warning');
    expect(diskUsageKind(90)).toBe('warning');
    expect(diskUsageKind(90.1)).toBe('danger');
  });
});

describe('StartTime', () => {
  it('counts the uptime on every second, with the start time as its title', () => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-12-20T20:03:05Z'));
    render(<StartTime startTime="2026-12-19T18:00:00Z" uptimeSeconds={93780} updatedAt={Date.now() - 5000} />);

    const uptime = screen.getByText('1d 02:03:05');
    expect(uptime.getAttribute('title')).toMatch(/December 19 2026 \d\d:00:00$/);

    act(() => {
      vi.advanceTimersByTime(1000);
    });
    expect(uptime.textContent).toBe('1d 02:03:06');
  });
});
