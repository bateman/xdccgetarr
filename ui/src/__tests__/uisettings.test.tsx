import { QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, within } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';
import { DEFAULT_UI_SETTINGS, uiSettingsOf } from 'Settings/UI/uiSettings';
import { UI_SETTINGS_KEY } from 'Settings/UI/UiSettingsProvider';
import { getTimeZone, setTimeZone } from 'Utilities/Date/dateParts';

const ui = {
  shortDateFormat: 'MMM D YYYY',
  longDateFormat: 'dddd, MMMM D YYYY',
  timeFormat: 'HH:mm',
  timeZone: '',
  showRelativeDates: true,
  theme: 'auto',
  headerColor: 'fullColor',
  enableColorImpairedMode: false,
};

describe('Settings › UI', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    window.localStorage.clear();
    setTimeZone('');
    const root = document.documentElement;
    delete root.dataset.theme;
    delete root.dataset.colorImpaired;
    delete root.dataset.headerColor;
  });

  function mockApi(initial: Record<string, unknown> = {}, logFileTime = new Date(2020, 1, 3, 17, 30).toISOString()) {
    let config: Record<string, unknown> = { logLevel: 'info', ...ui, ...initial };
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      const path = new URL(url, 'http://localhost').pathname.replace('/api/v1', '');
      const method = init?.method ?? 'GET';
      const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });
      if (path === '/auth') return json({ loggedIn: true });
      if (path === '/health') return json([]);
      if (path === '/config' && method === 'GET') return json(config);
      if (path === '/config' && method === 'PUT') {
        config = { ...config, ...JSON.parse(String(init?.body)) };
        return json(config);
      }
      if (path === '/log/file') {
        return json([
          { filename: 'xg.txt', lastWriteTime: logFileTime, size: 120 },
        ]);
      }
      if (path === '/system/task') {
        return json([
          {
            id: 1,
            name: 'Update Search Index',
            taskName: 'UpdateSearchIndex',
            interval: 1,
            lastExecution: new Date(2020, 1, 3, 17, 30).toISOString(),
            lastStartTime: new Date(2020, 1, 3, 17, 30).toISOString(),
            lastDuration: 1,
            nextExecution: new Date(2099, 1, 3, 17, 31).toISOString(),
            canRunNow: true,
            isRunning: false,
          },
        ]);
      }
      if (path === '/command') {
        return json([
          {
            id: 1,
            name: 'UpdateSearchIndex',
            commandName: 'Update Search Index',
            trigger: 'manual',
            status: 'completed',
            message: null,
            queued: new Date(2020, 1, 4, 8, 15).toISOString(),
            started: new Date(2020, 1, 4, 8, 15).toISOString(),
            ended: new Date(2020, 1, 4, 8, 16).toISOString(),
            body: {},
            duration: 60,
          },
        ]);
      }
      if (path === '/system/status') return json({ version: '4.0.0.0', appData: '/config/.config/XG/' });
      return json({ message: 'not found' }, 404);
    });
    vi.stubGlobal('fetch', fetchMock);
    return fetchMock;
  }

  const puts = (fetchMock: ReturnType<typeof mockApi>) =>
    fetchMock.mock.calls
      .filter(([url, init]) => String(url).endsWith('/config') && init?.method === 'PUT')
      .map(([, init]) => JSON.parse(String(init?.body)));

  function renderAt(path: string) {
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={createMemoryRouter(ROUTES, { initialEntries: [path] })} />
      </QueryClientProvider>
    );
  }

  const save = () => (screen.queryByTitle('Save Changes') ?? screen.getByTitle('No Changes')) as HTMLButtonElement;
  const select = (label: string) => screen.getByLabelText(label) as HTMLSelectElement;
  const options = (label: string) => within(select(label)).getAllByRole('option').map((option) => option.textContent);

  it("shows Sonarr's Dates and Style, with its choices", async () => {
    mockApi();
    renderAt('/settings/ui');

    expect(await screen.findByLabelText('Short Date Format')).toBeTruthy();
    expect(screen.getByText('Dates')).toBeTruthy();
    expect(screen.getByText('Style')).toBeTruthy();
    // what XG has no data for
    expect(screen.queryByText('Calendar')).toBeNull();
    expect(screen.queryByText('First Day of Week')).toBeNull();
    expect(screen.queryByText('UI Language')).toBeNull();

    // Sonarr's sample day, March 25 2014
    expect(options('Short Date Format')).toEqual(['Mar 25 2014', '25 Mar 2014', '03/25/2014', '03/25/2014', '25/03/2014', '2014-03-25']);
    expect(options('Long Date Format')).toEqual(['Tuesday, March 25 2014', 'Tuesday, 25 March 2014']);
    expect(options('Time Format')).toEqual(['5pm/5:30pm', '17:00/17:30']);
    // Sonarr's zones, after System default, below Time Format
    const zones = options('Time Zone');
    expect(zones.slice(0, 3)).toEqual(['System default', 'UTC', 'Africa/Abidjan']);
    expect(zones).toContain('America/New_York (Eastern)');
    expect(zones).toContain('Europe/Rome');
    expect(zones).toHaveLength(133);
    const labels = Array.from(document.querySelectorAll('label')).map((label) => label.textContent);
    expect(labels.indexOf('Time Zone')).toBe(labels.indexOf('Time Format') + 1);
    expect(options('Theme')).toEqual(['Auto', 'Light', 'Dark']);
    expect(options('Header Color')).toEqual(['Full Color', 'Gradient']);

    expect(select('Short Date Format').value).toBe('MMM D YYYY');
    expect(select('Time Format').value).toBe('HH:mm');
    expect(select('Time Zone').value).toBe('');
    expect(select('Theme').value).toBe('auto');
    expect((screen.getByLabelText('Show Relative Dates') as HTMLInputElement).checked).toBe(true);
    expect((screen.getByLabelText('Enable Color-Impaired Mode') as HTMLInputElement).checked).toBe(false);
    expect(screen.getByText('Show relative (Today/Yesterday/etc) or absolute dates')).toBeTruthy();
    expect(save().textContent).toBe('No Changes');
  });

  it('sends only what changed, and applies the style at once', async () => {
    const fetchMock = mockApi();
    renderAt('/settings/ui');
    await screen.findByLabelText('Theme');
    expect(document.documentElement.dataset.theme).toBe('light');

    fireEvent.change(select('Theme'), { target: { value: 'dark' } });
    fireEvent.change(select('Header Color'), { target: { value: 'gradient' } });
    fireEvent.click(screen.getByLabelText('Enable Color-Impaired Mode'));
    fireEvent.change(select('Time Format'), { target: { value: 'h(:mm)a' } });
    // nothing applies before the save, as in Sonarr
    expect(document.documentElement.dataset.theme).toBe('light');
    expect(save().textContent).toBe('Save Changes');

    fireEvent.click(save());
    await vi.waitFor(() =>
      expect(puts(fetchMock)).toEqual([
        { timeFormat: 'h(:mm)a', theme: 'dark', headerColor: 'gradient', enableColorImpairedMode: true },
      ])
    );
    await vi.waitFor(() => expect(document.documentElement.dataset.theme).toBe('dark'));
    expect(document.documentElement.dataset.headerColor).toBe('gradient');
    expect(document.documentElement.dataset.colorImpaired).toBe('');
    await vi.waitFor(() => expect(save().textContent).toBe('No Changes'));
    // the copy index.html paints the next first frame with
    expect(JSON.parse(window.localStorage.getItem(UI_SETTINGS_KEY) ?? '{}')).toMatchObject({ theme: 'dark', enableColorImpairedMode: true });

    // and back
    fireEvent.change(select('Theme'), { target: { value: 'light' } });
    fireEvent.click(screen.getByLabelText('Enable Color-Impaired Mode'));
    fireEvent.click(save());
    await vi.waitFor(() => expect(document.documentElement.dataset.theme).toBe('light'));
    expect(document.documentElement.dataset.colorImpaired).toBeUndefined();
  });

  it('dates on every page follow the saved formats', async () => {
    mockApi({ shortDateFormat: 'YYYY-MM-DD', longDateFormat: 'dddd, D MMMM YYYY', timeFormat: 'h(:mm)a' });
    renderAt('/system/logs/files');
    const cell = await screen.findByText('2020-02-03');
    expect(cell.getAttribute('title')).toBe('Monday, 3 February 2020 5:30pm');
  });

  it('dates on every page are in the saved time zone', async () => {
    mockApi({ shortDateFormat: 'YYYY-MM-DD', longDateFormat: 'dddd, D MMMM YYYY', timeZone: 'Asia/Tokyo' }, '2020-02-03T17:30:00Z');
    renderAt('/system/logs/files');
    // 17:30 UTC is 02:30 of the next day in Tokyo
    const cell = await screen.findByText('2020-02-04');
    expect(cell.getAttribute('title')).toBe('Tuesday, 4 February 2020 02:30');
    expect(getTimeZone()).toBe('Asia/Tokyo');
  });

  it('saves the time zone, and System default as empty', async () => {
    const fetchMock = mockApi();
    renderAt('/settings/ui');
    await screen.findByLabelText('Time Zone');
    fireEvent.change(select('Time Zone'), { target: { value: 'Europe/Rome' } });
    fireEvent.click(save());
    await vi.waitFor(() => expect(puts(fetchMock)).toEqual([{ timeZone: 'Europe/Rome' }]));
    await vi.waitFor(() => expect(getTimeZone()).toBe('Europe/Rome'));
    await vi.waitFor(() => expect(save().textContent).toBe('No Changes'));

    fireEvent.change(select('Time Zone'), { target: { value: '' } });
    fireEvent.click(save());
    await vi.waitFor(() => expect(puts(fetchMock)).toEqual([{ timeZone: 'Europe/Rome' }, { timeZone: '' }]));
    await vi.waitFor(() => expect(getTimeZone()).toBe(''));
  });

  it('the dates of System › Tasks follow them too', async () => {
    mockApi({ shortDateFormat: 'YYYY-MM-DD', longDateFormat: 'dddd, D MMMM YYYY', timeFormat: 'h(:mm)a', showRelativeDates: false });
    renderAt('/system/tasks');
    const last = await screen.findByText('2020-02-03');
    expect(last.getAttribute('title')).toBe('Monday, 3 February 2020 5:30pm');
    expect(screen.getByText('2099-02-03').getAttribute('title')).toBe('Tuesday, 3 February 2099 5:31:00pm');

    const runs = await screen.findAllByText('2020-02-04');
    expect(runs.map((cell) => cell.getAttribute('title'))).toEqual([
      'Tuesday, 4 February 2020 8:15am',
      'Tuesday, 4 February 2020 8:15am',
      'Tuesday, 4 February 2020 8:16am',
    ]);
  });

  it('starts from the copy of this browser until XG answers', async () => {
    window.localStorage.setItem(UI_SETTINGS_KEY, JSON.stringify({ ...ui, theme: 'dark' }));
    mockApi({ theme: 'light' });
    renderAt('/settings/ui');
    expect(document.documentElement.dataset.theme).toBe('dark');
    await vi.waitFor(() => expect(document.documentElement.dataset.theme).toBe('light'));
  });

  it('asks nothing of /config before the login, and paints the copy of this browser', async () => {
    window.localStorage.setItem(UI_SETTINGS_KEY, JSON.stringify({ ...ui, theme: 'dark', enableColorImpairedMode: true }));
    const fetchMock = mockApi();
    fetchMock.mockImplementation(async (url: string) =>
      String(url).endsWith('/auth')
        ? new Response(JSON.stringify({ loggedIn: false }))
        : new Response(JSON.stringify({ message: 'not logged in' }), { status: 401 })
    );
    renderAt('/settings/ui');
    expect(await screen.findByLabelText('Password')).toBeTruthy();
    expect(document.documentElement.dataset.theme).toBe('dark');
    expect(document.documentElement.dataset.colorImpaired).toBe('');
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes('/config'))).toBe(false);
  });

  it("follows the system's theme with Auto, from the first frame after the switch", async () => {
    let isDark = true;
    const listeners = new Set<() => void>();
    vi.stubGlobal('matchMedia', (query: string) => ({
      media: query,
      get matches() {
        return query.includes('dark') && isDark;
      },
      addEventListener: (_: string, listener: () => void) => listeners.add(listener),
      removeEventListener: (_: string, listener: () => void) => listeners.delete(listener),
    }));
    const fetchMock = mockApi({ theme: 'light' });
    renderAt('/settings/ui');
    await vi.waitFor(() => expect(document.documentElement.dataset.theme).toBe('light'));

    // the system turns light while Light is chosen, then Auto is saved
    isDark = false;
    listeners.forEach((listener) => listener());
    // every theme painted from here on: never the stale dark one
    const painted: (string | null)[] = [];
    const observer = new MutationObserver(() => painted.push(document.documentElement.getAttribute('data-theme')));
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    await screen.findByLabelText('Theme');
    fireEvent.change(select('Theme'), { target: { value: 'auto' } });
    fireEvent.click(save());
    await vi.waitFor(() => expect(puts(fetchMock)).toEqual([{ theme: 'auto' }]));
    await vi.waitFor(() => expect(save().textContent).toBe('No Changes'));
    expect(document.documentElement.dataset.theme).toBe('light');
    await Promise.resolve();
    observer.disconnect();
    expect(painted).not.toContain('dark');

    // and dark again, at once
    isDark = true;
    act(() => listeners.forEach((listener) => listener()));
    expect(document.documentElement.dataset.theme).toBe('dark');
  });

  it('takes a choice of the page only, the default else', () => {
    expect(uiSettingsOf(null)).toEqual(DEFAULT_UI_SETTINGS);
    expect(uiSettingsOf({ timeZone: 'Mars/Olympus' }).timeZone).toBe('');
    expect(uiSettingsOf({ timeZone: 'Europe/Rome' }).timeZone).toBe('Europe/Rome');
    expect(uiSettingsOf({ theme: 'blue', timeFormat: 'h(:mm)a', showRelativeDates: 'no', shortDateFormat: 'DD/MM/YYYY' })).toEqual({
      ...DEFAULT_UI_SETTINGS,
      timeFormat: 'h(:mm)a',
      shortDateFormat: 'DD/MM/YYYY',
    });
  });

  it('is on the Settings page and in the sidebar', async () => {
    mockApi();
    renderAt('/settings');
    expect(await screen.findByText('Date and color impaired options')).toBeTruthy();
    expect(screen.getAllByRole('link', { name: /^UI/ }).length).toBeGreaterThan(0);
  });
});
