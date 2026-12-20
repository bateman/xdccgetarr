import { QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, within } from '@testing-library/react';
import React from 'react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppRoutes, createQueryClient } from 'App/App';
import { resetOptionsStores } from 'Helpers/Hooks/useOptionsStore';
import { resetPage } from 'Helpers/Hooks/usePage';
import { formatSpeed, percent } from 'Utilities/Number/format';
import formatBytes from 'Utilities/Number/formatBytes';

type Handler = (method: string, path: string, body?: unknown) => unknown;

// an answer that never comes: the change stays pending
const NEVER = Symbol('never');

function mockApi(handler: Handler) {
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const path = url.replace('/api/v1', '');
    const method = init?.method ?? 'GET';
    if (path === '/auth') return new Response(JSON.stringify({ loggedIn: true }), { status: 200 });
    const result = handler(method, path, init?.body ? JSON.parse(String(init.body)) : undefined);
    if (result === NEVER) return new Promise<Response>(() => {});
    return result === undefined
      ? new Response(JSON.stringify({ message: 'not found' }), { status: 404 })
      : new Response(JSON.stringify(result), { status: 200 });
  });
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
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

const packet = {
  guid: 'p1', botGuid: 'b1', botName: 'EX|Film|01', channelName: '#example', serverName: 'irc.example.org',
  id: 7, name: 'Example.2026.mkv', size: 1073741824, enabled: false, connected: true, downloading: false,
};

// the table options and pages live as long as the app, and in localStorage
afterEach(() => {
  vi.unstubAllGlobals();
  window.localStorage.clear();
  resetOptionsStores();
  resetPage('queue');
  resetPage('history');
  resetPage('events');
});

// the requests to a route, as a URL to read the parameters from
function requests(fetchMock: ReturnType<typeof mockApi>, route: string, method = 'GET') {
  return fetchMock.mock.calls
    .filter(([url, init]) => String(url).startsWith(`/api/v1${route}`) && (init?.method ?? 'GET') === method)
    .map(([url]) => new URL(String(url), 'http://localhost'));
}

describe('SearchPage', () => {
  it('searches the known packets and starts a download', async () => {
    const fetchMock = mockApi((method, path) => {
      if (method === 'GET' && path.startsWith('/packets?')) {
        return { page: 1, pageSize: 50, totalRecords: 1, records: [packet] };
      }
      if (method === 'PUT' && path === '/packets/p1') return packet;
      if (path === '/files') return [];
      return undefined;
    });
    renderAt('/');
    fireEvent.change(await screen.findByLabelText('Search term'), { target: { value: 'example 2026' } });
    fireEvent.click(screen.getByText('Search known packets'));
    expect(await screen.findByText('Example.2026.mkv')).toBeTruthy();
    expect(screen.getByText('1 GiB')).toBeTruthy();
    const call = fetchMock.mock.calls.find(([url]) => String(url).startsWith('/api/v1/packets?'));
    expect(String(call?.[0])).toContain('term=example+2026');

    const searches = () => fetchMock.mock.calls.filter(([url]) => String(url).startsWith('/api/v1/packets?')).length;
    const before = searches();
    fireEvent.click(screen.getByTitle('Download'));
    await vi.waitFor(() =>
      expect(fetchMock.mock.calls.some(([url, init]) => url === '/api/v1/packets/p1' && init?.method === 'PUT')).toBe(true)
    );
    // the packets again, for the icon of the one now queued
    await vi.waitFor(() => expect(searches()).toBeGreaterThan(before));
  });

  it('spins only the row whose download is starting', async () => {
    const other = { ...packet, guid: 'p2', id: 8, name: 'Example.2025.mkv' };
    mockApi((method, path) => {
      if (method === 'GET' && path.startsWith('/packets?')) {
        return { page: 1, pageSize: 50, totalRecords: 2, records: [packet, other] };
      }
      if (method === 'PUT' && path === '/packets/p1') return NEVER;
      return undefined;
    });
    renderAt('/');
    fireEvent.change(await screen.findByLabelText('Search term'), { target: { value: 'example' } });
    fireEvent.click(screen.getByText('Search known packets'));
    const row = (name: string) => screen.getByText(name).closest('tr') as HTMLElement;
    const button = (name: string) => within(row(name)).getByTitle('Download') as HTMLButtonElement;
    await screen.findByText('Example.2026.mkv');

    fireEvent.click(button('Example.2026.mkv'));
    await vi.waitFor(() => expect(button('Example.2026.mkv').disabled).toBe(true));
    expect(button('Example.2025.mkv').disabled).toBe(false);
  });

  it('asks the networks only when told to', async () => {
    const fetchMock = mockApi((method, path) => {
      if (method === 'GET' && path.startsWith('/release?')) {
        return [{ guid: 'p1', title: 'Example.2026.mkv', size: 1, botName: 'EX|Film|01', channelName: '#example', serverName: 'irc.example.org', packetId: 7 }];
      }
      return undefined;
    });
    renderAt('/');
    fireEvent.change(await screen.findByLabelText('Search term'), { target: { value: 'example' } });
    expect(fetchMock.mock.calls.some(([url]) => String(url).startsWith('/api/v1/release'))).toBe(false);
    fireEvent.click(screen.getByText('Ask the networks'));
    expect(await screen.findByText('Example.2026.mkv')).toBeTruthy();
  });
});

describe('QueuePage', () => {
  it('shows progress, speed and who asked for it', async () => {
    mockApi((method, path) =>
      method === 'GET' && path === '/files'
        ? [{
            guid: 'f1', name: 'Example.2026.mkv', size: 1000, currentSize: 250, speed: 2048, timeMissing: 90,
            botName: 'EX|Film|01', state: 'downloading', arrJob: { nzoId: 'x', category: 'radarr' },
          }]
        : undefined
    );
    renderAt('/activity/queue');
    expect(await screen.findByText('Example.2026.mkv')).toBeTruthy();
    expect(screen.getByText('radarr')).toBeTruthy();
    expect(screen.getByText('2 KiB/s')).toBeTruthy();
    // the total only; what is left in the time's tooltip, as Sonarr's
    expect(screen.getByText('1000 B')).toBeTruthy();
    expect(screen.getByText('00:01:30').getAttribute('title')).toBe('750 B / 1000 B');
    expect(screen.getByTitle('Downloading')).toBeTruthy();
    expect(screen.getByRole('meter').closest('[title]')?.getAttribute('title')).toBe('25.0%');
    // Sonarr's column order: status, name, for, bot, size, speed, time left, progress
    const headers = [...document.querySelectorAll('thead th')].map((th) => th.textContent);
    expect(headers.slice(2, 9)).toEqual(['Name', 'For', 'Bot', 'Size', 'Speed', 'Time Left', 'Progress']);
  });

  const files = [
    { guid: 'f1', name: 'Example.2026.mkv', size: 1000, currentSize: 250, speed: 2048, timeMissing: 90, botName: 'EX|Film|01', state: 'downloading' },
    { guid: 'f2', name: 'Example.Show.1x05.mkv', size: 1000, currentSize: 0, speed: 0, timeMissing: 0, botName: 'EX|Serie|01', state: 'incomplete' },
  ];

  it('removes a download only after the modal confirms it', async () => {
    const fetchMock = mockApi((method, path) => {
      if (method === 'GET' && path === '/files') return files;
      if (method === 'DELETE' && path === '/files/f1') return {};
      return undefined;
    });
    const deletes = () => fetchMock.mock.calls.filter(([, init]) => init?.method === 'DELETE');
    renderAt('/activity/queue');
    // a time not known yet, and a file that waits
    expect(await screen.findByText('-')).toBeTruthy();
    expect(screen.getByTitle('Queued')).toBeTruthy();

    fireEvent.click(screen.getByLabelText('Remove Example.2026.mkv from queue'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Remove - Example.2026.mkv')).toBeTruthy();
    expect(within(dialog).getByText("Are you sure you want to remove 'Example.2026.mkv' from the queue?")).toBeTruthy();
    fireEvent.click(within(dialog).getByText('Close'));
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(deletes()).toHaveLength(0);

    fireEvent.click(screen.getByLabelText('Remove Example.2026.mkv from queue'));
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Remove' }));
    await vi.waitFor(() => expect(deletes().map(([url]) => url)).toEqual(['/api/v1/files/f1']));
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('spins only the row being removed', async () => {
    mockApi((method, path) => {
      if (method === 'GET' && path === '/files') return files;
      if (method === 'DELETE' && path === '/files/f1') return NEVER;
      return undefined;
    });
    renderAt('/activity/queue');
    const button = (name: string) => screen.getByLabelText(`Remove ${name} from queue`) as HTMLButtonElement;
    fireEvent.click(await screen.findByLabelText('Remove Example.2026.mkv from queue'));
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Remove' }));
    await vi.waitFor(() => expect(button('Example.2026.mkv').disabled).toBe(true));
    expect(button('Example.Show.1x05.mkv').disabled).toBe(false);
  });

  it('says so when the queue is empty', async () => {
    mockApi((method, path) => (method === 'GET' && path === '/files' ? [] : undefined));
    renderAt('/activity/queue');
    expect(await screen.findByText('Queue is empty')).toBeTruthy();
    expect(screen.getByText('Activity ·')).toBeTruthy();
  });

  const three = [
    ...files,
    { guid: 'f3', name: 'Example.Show.1x06.mkv', size: 1000, currentSize: 500, speed: 0, timeMissing: 0, botName: 'EX|Serie|01', state: 'downloading' },
  ];
  const checkbox = (name: string) =>
    within(screen.getByText(name).closest('tr') as HTMLElement).getByLabelText('Select row') as HTMLInputElement;

  it('removes the selected downloads only after the modal confirms it', async () => {
    const fetchMock = mockApi((method, path) => {
      if (method === 'GET' && path === '/files') return three;
      if (method === 'DELETE') return {};
      return undefined;
    });
    renderAt('/activity/queue');
    await screen.findByText('Example.2026.mkv');
    const removeSelected = () => screen.getByTitle('Remove Selected') as HTMLButtonElement;
    expect(removeSelected().disabled).toBe(true);

    fireEvent.click(checkbox('Example.2026.mkv'));
    fireEvent.click(checkbox('Example.Show.1x06.mkv'));
    expect(removeSelected().disabled).toBe(false);
    fireEvent.click(removeSelected());
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Remove Selected Items')).toBeTruthy();
    expect(within(dialog).getByText('Are you sure you want to remove 2 items from the queue?')).toBeTruthy();
    fireEvent.click(within(dialog).getByText('Close'));
    expect(requests(fetchMock, '/files', 'DELETE')).toHaveLength(0);
    // still selected after Close
    expect(checkbox('Example.2026.mkv').checked).toBe(true);

    fireEvent.click(removeSelected());
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Remove' }));
    await vi.waitFor(() =>
      expect(requests(fetchMock, '/files', 'DELETE').map((url) => url.pathname).sort()).toEqual(['/api/v1/files/f1', '/api/v1/files/f3'])
    );
    expect(checkbox('Example.Show.1x05.mkv').checked).toBe(false);
  });

  it('shows a failed removal of the selection, not only the last one', async () => {
    mockApi((method, path) => {
      if (method === 'GET' && path === '/files') return three;
      // the first DELETE fails, the last one succeeds
      if (method === 'DELETE' && path === '/files/f3') return {};
      return undefined;
    });
    renderAt('/activity/queue');
    await screen.findByText('Example.2026.mkv');
    fireEvent.click(checkbox('Example.2026.mkv'));
    fireEvent.click(checkbox('Example.Show.1x06.mkv'));
    fireEvent.click(screen.getByTitle('Remove Selected'));
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Remove' }));
    expect(await screen.findByText(/Could not remove the download/)).toBeTruthy();
  });

  it('selects all rows, and a range with shift', async () => {
    mockApi((method, path) => (method === 'GET' && path === '/files' ? three : undefined));
    renderAt('/activity/queue');
    await screen.findByText('Example.2026.mkv');
    const selectAll = screen.getByLabelText('Select All') as HTMLInputElement;

    fireEvent.click(selectAll);
    expect(three.every((file) => checkbox(file.name).checked)).toBe(true);
    fireEvent.click(screen.getByTitle('Remove Selected'));
    expect(within(await screen.findByRole('dialog')).getByText('Are you sure you want to remove 3 items from the queue?')).toBeTruthy();
    fireEvent.click(within(screen.getByRole('dialog')).getByText('Close'));

    fireEvent.click(selectAll);
    expect(three.some((file) => checkbox(file.name).checked)).toBe(false);
    // the first, then the last with shift: the one between too
    fireEvent.click(checkbox('Example.2026.mkv'));
    fireEvent.click(checkbox('Example.Show.1x06.mkv'), { shiftKey: true });
    expect(three.every((file) => checkbox(file.name).checked)).toBe(true);
  });

  it('stops refreshing while a row is selected', async () => {
    // only the polling's clock: the answers still come at once
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });

    try {
      const fetchMock = mockApi((method, path) => (method === 'GET' && path === '/files' ? three : undefined));
      renderAt('/activity/queue');
      await screen.findByText('Example.2026.mkv');
      const reads = () => requests(fetchMock, '/files').length;
      const wait = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));

      let before = reads();
      await wait(4100);
      expect(reads()).toBeGreaterThan(before);

      fireEvent.click(checkbox('Example.2026.mkv'));
      before = reads();
      await wait(10000);
      expect(reads()).toBe(before);

      // and again once nothing is selected
      fireEvent.click(checkbox('Example.2026.mkv'));
      await wait(4100);
      expect(reads()).toBeGreaterThan(before);
    } finally {
      vi.useRealTimers();
    }
  });

  it('hides a column from the table options', async () => {
    mockApi((method, path) => (method === 'GET' && path === '/files' ? files : undefined));
    renderAt('/activity/queue');
    expect(await screen.findByText('EX|Film|01')).toBeTruthy();

    fireEvent.click(screen.getByTitle('Options'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Table Options')).toBeTruthy();
    expect((within(dialog).getByLabelText('Page Size') as HTMLInputElement).value).toBe('20');
    fireEvent.click(within(dialog).getByText('Bot').closest('label')?.querySelector('input') as HTMLInputElement);
    expect(screen.queryByText('EX|Film|01')).toBeNull();
    expect([...document.querySelectorAll('thead th')].map((th) => th.textContent)).not.toContain('Bot');
    // the status and actions columns stay
    expect((within(dialog).getByText('Status').closest('label')?.querySelector('input') as HTMLInputElement).disabled).toBe(true);
    // and the choice is kept for the next visit
    expect(window.localStorage.getItem('xdccgetarr_queue_options')).toContain('"name":"botName","isVisible":false');
  });

  it('sorts the files and pages them', async () => {
    const many = Array.from({ length: 25 }, (_, i) => ({
      guid: `g${i}`, name: `File.${String(i).padStart(2, '0')}.mkv`, size: 1000 + i, currentSize: 0, speed: 0, timeMissing: 0, botName: 'EX|Film|01', state: 'incomplete',
    }));
    mockApi((method, path) => (method === 'GET' && path === '/files' ? many : undefined));
    renderAt('/activity/queue');
    // XG's order, 20 to a page
    expect(await screen.findByText('File.00.mkv')).toBeTruthy();
    expect(screen.queryByText('File.20.mkv')).toBeNull();
    expect(screen.getByText('Total records: 25')).toBeTruthy();

    fireEvent.click(screen.getByText('Size'));
    fireEvent.click(screen.getByText('Size'));
    // the biggest first
    expect(document.querySelector('tbody tr')?.textContent).toContain('File.24.mkv');
    fireEvent.click(screen.getByLabelText('Go to next page'));
    expect(screen.getByText('File.00.mkv')).toBeTruthy();
    expect(screen.queryByText('File.24.mkv')).toBeNull();
  });
});

describe('format', () => {
  it('formats sizes as Sonarr, speeds and percentages', () => {
    expect(formatBytes(512)).toBe('512 B');
    expect(formatBytes(1536)).toBe('1.5 KiB');
    expect(formatBytes(1574000000)).toBe('1.5 GiB');
    expect(formatBytes(0)).toBe('0 B');
    expect(formatBytes('x')).toBe('');
    expect(formatSpeed(2048)).toBe('2 KiB/s');
    expect(formatSpeed(0)).toBe('');
    expect(percent(5, 0)).toBe(0);
    expect(percent(50, 40)).toBe(100);
  });
});

describe('packet columns', () => {
  it('sort only by keys the API accepts', async () => {
    const { packetColumns, PACKET_SORT_KEYS } = await import('Search/SearchPage');
    const sortable = packetColumns.filter((c) => c.isSortable).map((c) => c.name);
    expect(sortable.length).toBeGreaterThan(0);
    sortable.forEach((name) => expect(PACKET_SORT_KEYS).toContain(name));
  });
});

describe('HistoryPage', () => {
  const now = new Date();
  const jobs = [
    { nzoId: 'a', name: 'Example.Show.1x01.mkv', category: 'sonarr', client: 'Sonarr', status: 'completed', size: 1073741824, added: '2026-12-19T12:00:00Z', completed: now.toISOString(), storage: '/downloads/sonarr/Example.Show.1x01.mkv' },
    { nzoId: 'b', name: 'Example.2026.mkv', category: 'radarr', client: null, status: 'failed', size: 0, completed: '2026-12-19T19:00:00Z', failMessage: 'The bot only offers passive DCC transfers' },
  ];
  const history = (method: string, path: string) =>
    method === 'GET' && path.startsWith('/history?') ? { page: 1, pageSize: 20, totalRecords: 2, records: jobs } : undefined;

  it('shows finished jobs, newest first', async () => {
    const fetchMock = mockApi(history);
    renderAt('/activity/history');
    expect(await screen.findByText('Example.Show.1x01.mkv')).toBeTruthy();
    expect(screen.getByText('sonarr')).toBeTruthy();
    expect(screen.getByText('1 GiB')).toBeTruthy();
    expect(screen.getByTitle('Download completed')).toBeTruthy();
    expect(screen.getByTitle('Download failed')).toBeTruthy();
    // the reason is in the details now
    expect(screen.queryByText('The bot only offers passive DCC transfers')).toBeNull();
    const [url] = requests(fetchMock, '/history');
    expect(Object.fromEntries(url.searchParams)).toEqual({ page: '1', pageSize: '20', sortKey: 'completed', sortDirection: 'descending' });
    // finished today: the time only, the whole date in the tooltip
    expect(screen.getByText('Date')).toBeTruthy();
    const time = `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`;
    expect(screen.getByText(time).getAttribute('title')).toContain(String(now.getFullYear()));
  });

  it('shows the details of a job', async () => {
    mockApi(history);
    renderAt('/activity/history');
    fireEvent.click(await screen.findByLabelText('Details for Example.2026.mkv'));
    let dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Download Failed')).toBeTruthy();
    expect(within(dialog).getByText('Grab ID').nextSibling?.textContent).toBe('b');
    expect(within(dialog).getByText('Message').nextSibling?.textContent).toBe('The bot only offers passive DCC transfers');
    expect(within(dialog).queryByText('Source')).toBeNull();
    fireEvent.click(within(dialog).getByText('Close'));
    expect(screen.queryByRole('dialog')).toBeNull();

    fireEvent.click(screen.getByLabelText('Details for Example.Show.1x01.mkv'));
    dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Download Completed')).toBeTruthy();
    const value = (title: string) => within(dialog).getByText(title).nextSibling?.textContent;
    expect(value('Name')).toBe('Example.Show.1x01.mkv');
    expect(value('Category')).toBe('sonarr');
    expect(value('Client')).toBe('Sonarr');
    expect(value('Size')).toBe('1 GiB');
    expect(value('Added')).toMatch(/December 19 2026 \d\d:\d\d:\d\d$/);
    expect(value('Source')).toBe('/downloads/sonarr/Example.Show.1x01.mkv');
    expect(within(dialog).queryByText('Grab ID')).toBeNull();
  });

  it('asks XG for the filter and the sort', async () => {
    const fetchMock = mockApi(history);
    renderAt('/activity/history');
    await screen.findByText('Example.2026.mkv');
    const last = () => Object.fromEntries(requests(fetchMock, '/history').at(-1)!.searchParams);

    fireEvent.click(screen.getByText('Filter'));
    fireEvent.click(await screen.findByRole('menuitemradio', { name: 'Failed' }));
    await vi.waitFor(() => expect(last()).toMatchObject({ page: '1', filter: 'failed' }));

    // a new key keeps the direction, the same key turns it
    fireEvent.click(screen.getByText('Name'));
    await vi.waitFor(() => expect(last()).toMatchObject({ sortKey: 'name', sortDirection: 'descending', filter: 'failed' }));
    fireEvent.click(screen.getByText('Name'));
    await vi.waitFor(() => expect(last()).toMatchObject({ sortKey: 'name', sortDirection: 'ascending' }));

    fireEvent.click(screen.getByText('Filter'));
    fireEvent.click(await screen.findByRole('menuitemradio', { name: 'All' }));
    await vi.waitFor(() => expect(last().filter).toBeUndefined());
  });

  it('comes back to the page it showed', async () => {
    const fetchMock = mockApi((method, path) =>
      method === 'GET' && path.startsWith('/history?') ? { page: 1, pageSize: 20, totalRecords: 45, records: jobs } : undefined
    );
    const first = renderAt('/activity/history');
    await screen.findByText('Example.2026.mkv');
    fireEvent.click(screen.getByLabelText('Go to next page'));
    await vi.waitFor(() => expect(requests(fetchMock, '/history').at(-1)?.searchParams.get('page')).toBe('2'));
    first.unmount();

    // as after Back: the same page again
    renderAt('/activity/history');
    await screen.findByText('Example.2026.mkv');
    expect(requests(fetchMock, '/history').at(-1)?.searchParams.get('page')).toBe('2');
  });

  it('reads the history again on Refresh', async () => {
    const fetchMock = mockApi((method, path) =>
      method === 'GET' && path.startsWith('/history?') ? { page: 1, pageSize: 50, totalRecords: 0, records: [] } : undefined
    );
    const reads = () => fetchMock.mock.calls.filter(([url]) => String(url).startsWith('/api/v1/history')).length;
    renderAt('/activity/history');
    expect(await screen.findByText('No history found')).toBeTruthy();
    const before = reads();
    fireEvent.click(screen.getByTitle('Refresh'));
    await vi.waitFor(() => expect(reads()).toBe(before + 1));
  });
});

describe('EventsPage', () => {
  it('words the event types and names what they are about', async () => {
    mockApi((method, path) =>
      method === 'GET' && path.startsWith('/notifications?')
        ? {
            page: 1, pageSize: 50, totalRecords: 4, records: [
              { guid: 'n1', type: 'channelBanned', level: 'error', time: '2026-12-19T20:00:00Z', objectName1: '#example', parentName1: 'irc.example.org' },
              { guid: 'n2', type: 'packetCompleted', level: 'info', time: '2026-12-19T19:00:00Z', objectName1: 'Example.2026.mkv', parentName1: 'EX|Film|01' },
              { guid: 'n3', type: 'somethingNew', level: 'debug', time: null },
              { guid: 'n4', type: 'packetIncomplete', level: 'warning', time: '2026-12-19T18:00:00Z', objectName1: 'Example.2025.mkv', parentName1: 'EX|Film|01' },
            ],
          }
        : undefined
    );
    renderAt('/system/events');
    expect(await screen.findByText('Banned from the channel')).toBeTruthy();
    expect(screen.getByText('#example (irc.example.org)')).toBeTruthy();
    expect(screen.getByText('Packet is complete')).toBeTruthy();
    expect(screen.getByText('Example.2026.mkv (EX|Film|01)')).toBeTruthy();
    expect(screen.getByText('Something new')).toBeTruthy();
    // the time right after the level icon, as Sonarr's events
    const cells = screen.getByText('Packet is complete').closest('tr')?.querySelectorAll('td');
    expect(cells?.[1].getAttribute('title')).toMatch(/2026 \d\d:\d\d$/);
    // Sonarr's level icons, the level in the tooltip
    const level = (text: string) => screen.getByText(text).closest('tr')?.querySelector('td [title]');
    expect(level('Banned from the channel')?.getAttribute('title')).toBe('error');
    expect(level('Banned from the channel')?.querySelector('svg')?.getAttribute('class')).toContain('lucide-bug');
    expect(level('Packet is not complete')?.getAttribute('title')).toBe('warning');
    expect(level('Packet is complete')?.getAttribute('title')).toBe('info');
    expect(level('Something new')?.getAttribute('title')).toBe('debug');
  });

  it('says so when nothing happened, and reads again on Refresh', async () => {
    const fetchMock = mockApi((method, path) =>
      method === 'GET' && path.startsWith('/notifications?') ? { page: 1, pageSize: 50, totalRecords: 0, records: [] } : undefined
    );
    const reads = () => fetchMock.mock.calls.filter(([url]) => String(url).startsWith('/api/v1/notifications')).length;
    renderAt('/system/events');
    expect(await screen.findByText('No events found')).toBeTruthy();
    const before = reads();
    fireEvent.click(screen.getByTitle('Refresh'));
    await vi.waitFor(() => expect(reads()).toBe(before + 1));
  });

  const events = (method: string, path: string) =>
    method === 'GET' && path.startsWith('/notifications?')
      ? { page: 1, pageSize: 50, totalRecords: 1, records: [{ guid: 'n1', type: 'channelBanned', level: 'error', time: '2026-12-19T20:00:00Z', objectName1: '#example' }] }
      : method === 'DELETE' && path === '/notifications' ? {} : undefined;

  it('clears the events only after the modal confirms it', async () => {
    const fetchMock = mockApi(events);
    renderAt('/system/events');
    await screen.findByText('Banned from the channel');

    fireEvent.click(screen.getByTitle('Clear'));
    let dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Clear Events')).toBeTruthy();
    expect(within(dialog).getByText('Are you sure you want to clear all events?')).toBeTruthy();
    fireEvent.click(within(dialog).getByText('Cancel'));
    expect(requests(fetchMock, '/notifications', 'DELETE')).toHaveLength(0);

    const reads = requests(fetchMock, '/notifications').length;
    fireEvent.click(screen.getByTitle('Clear'));
    dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Clear' }));
    await vi.waitFor(() => expect(requests(fetchMock, '/notifications', 'DELETE')).toHaveLength(1));
    // and reads them again
    await vi.waitFor(() => expect(requests(fetchMock, '/notifications').length).toBeGreaterThan(reads));
  });

  it('asks XG for a level and the order', async () => {
    const fetchMock = mockApi(events);
    renderAt('/system/events');
    await screen.findByText('Banned from the channel');
    const last = () => Object.fromEntries(requests(fetchMock, '/notifications').at(-1)!.searchParams);
    expect(last()).toEqual({ page: '1', pageSize: '50', sortDirection: 'descending' });

    fireEvent.click(screen.getByText('Filter'));
    const menu = await screen.findByRole('menu');
    expect(within(menu).getAllByRole('menuitemradio').map((item) => item.textContent)).toEqual(['All', 'Info', 'Warning', 'Error']);
    fireEvent.click(within(menu).getByRole('menuitemradio', { name: 'Error' }));
    await vi.waitFor(() => expect(last()).toMatchObject({ level: 'error' }));

    fireEvent.click(screen.getByText('Time'));
    await vi.waitFor(() => expect(last()).toMatchObject({ level: 'error', sortDirection: 'ascending' }));

    // the page size only: the columns stay
    fireEvent.click(screen.getByTitle('Options'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByLabelText('Page Size')).toBeTruthy();
    expect(within(dialog).queryByText('Columns')).toBeNull();
  });
});

const config = {
  autoRegisterNickserv: false,
  fileHandlers: [{ regex: '\\.rar$', process: { command: '/usr/bin/unrar', arguments: 'x %FILE%', next: null } }],
  ircNick: 'xg-example', ircPasswordSet: true, ircRegisterEmail: '',
  maxDownloadSpeedInKB: 0, readyPath: '/downloads/', tempPath: '/config/temp/',
  useWebserver: true, webserverPort: 5556, maxDownloads: 3,
};

describe('GeneralSettingsPage', () => {
  it('shows the settings and sends only what changed', async () => {
    const fetchMock = mockApi((method, path, body) => {
      if (path === '/config' && method === 'GET') return config;
      if (path === '/config' && method === 'PUT') return { ...config, ...(body as object) };
      return undefined;
    });
    renderAt('/settings/general');
    const nick = (await screen.findByLabelText('Nick')) as HTMLInputElement;
    expect(nick.value).toBe('xg-example');
    expect(screen.getByText('Set. Leave it empty to keep it.')).toBeTruthy();
    expect((screen.getByLabelText('NickServ password') as HTMLInputElement).value).toBe('');
    expect(screen.getByText('/usr/bin/unrar x %FILE%')).toBeTruthy();
    expect(screen.queryByLabelText('Use Elasticsearch')).toBeNull();

    fireEvent.change(screen.getByLabelText('Downloads at once'), { target: { value: '5' } });
    fireEvent.change(nick, { target: { value: 'xg example' } });
    expect(screen.getByText('Required, without spaces')).toBeTruthy();
    expect((screen.getByText('Save').closest('button') as HTMLButtonElement).disabled).toBe(true);

    fireEvent.change(nick, { target: { value: 'xg-example' } });
    fireEvent.click(screen.getByText('Save'));
    await vi.waitFor(() => {
      const put = fetchMock.mock.calls.find(([url, init]) => url === '/api/v1/config' && init?.method === 'PUT');
      expect(JSON.parse(String(put?.[1]?.body))).toEqual({ maxDownloads: 5 });
    });
    expect(await screen.findByText('Saved.')).toBeTruthy();
  });
});

describe('ApiKeysPage', () => {
  const apiKeys = [
    { id: 'k1', name: 'Prowlarr', key: '3f2b8c1e-5d4a-4c7b-9e1f-0a6d2b7c8e91', enabled: true, successCount: 12, errorCount: 3 },
    { id: 'k2', name: 'Sonarr', key: 'c4e7a1b2-9d8f-4e6c-a5b3-f1e2d3c4b5a6', enabled: false, successCount: 0, errorCount: 0 },
  ];

  it('lists the keys and enables one', async () => {
    const fetchMock = mockApi((method, path, body) => {
      if (path === '/apikeys' && method === 'GET') return apiKeys;
      if (path === '/apikeys/k2' && method === 'PUT') return { ...apiKeys[1], ...(body as object) };
      return undefined;
    });
    renderAt('/settings/apikeys');
    expect(await screen.findByText('Prowlarr')).toBeTruthy();
    expect(screen.getByText('3f2b8c1e-5d4a-4c7b-9e1f-0a6d2b7c8e91')).toBeTruthy();
    expect(screen.getByText('12')).toBeTruthy();

    fireEvent.click(screen.getByTitle('Disabled: click to enable'));
    await vi.waitFor(() => {
      const put = fetchMock.mock.calls.find(([url, init]) => url === '/api/v1/apikeys/k2' && init?.method === 'PUT');
      expect(JSON.parse(String(put?.[1]?.body))).toEqual({ enabled: true });
      // no request names a key in its URL: proxies log URLs
      expect(fetchMock.mock.calls.some(([url]) => apiKeys.some((k) => String(url).includes(k.key)))).toBe(false);
    });
  });

  it('adds a key by name', async () => {
    const fetchMock = mockApi((method, path) => {
      if (path === '/apikeys' && method === 'GET') return apiKeys;
      if (path === '/apikeys' && method === 'POST') return { ...apiKeys[0], id: 'k3', name: 'Radarr' };
      return undefined;
    });
    renderAt('/settings/apikeys');
    fireEvent.change(await screen.findByLabelText('Name of the new key'), { target: { value: ' Radarr ' } });
    fireEvent.click(screen.getByText('Add'));
    await vi.waitFor(() => {
      const post = fetchMock.mock.calls.find(([url, init]) => url === '/api/v1/apikeys' && init?.method === 'POST');
      expect(JSON.parse(String(post?.[1]?.body))).toEqual({ name: 'Radarr' });
    });
  });

  it('deletes a key after the modal warns what stops working', async () => {
    const fetchMock = mockApi((method, path) => {
      if (path === '/apikeys' && method === 'GET') return apiKeys;
      if (path === '/apikeys/k1' && method === 'DELETE') return {};
      return undefined;
    });
    renderAt('/settings/apikeys');
    fireEvent.click((await screen.findAllByTitle('Delete'))[0]);
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Delete API Key')).toBeTruthy();
    expect(within(dialog).getByText(/'Prowlarr'\? What uses it can no longer log in\./)).toBeTruthy();
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'DELETE')).toBe(false);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await vi.waitFor(() =>
      expect(fetchMock.mock.calls.some(([url, init]) => url === '/api/v1/apikeys/k1' && init?.method === 'DELETE')).toBe(true)
    );
  });
});

const server = { guid: 's1', name: 'irc.example.org', port: 6667, enabled: true, connected: true, channelCount: 2 };

describe('NetworksPage', () => {
  it('adds a server and shows the network definitions', async () => {
    const fetchMock = mockApi((method, path) => {
      if (path === '/servers' && method === 'GET') return [server];
      if (path === '/servers' && method === 'POST') return { ...server, guid: 's2', name: 'ircs://irc.example.net', port: 6697 };
      if (path === '/networks') {
        return [{ id: 'example', file: 'example.json', name: 'Example', host: 'irc.example.org', port: 6697, tls: true, channels: ['#example', '#example-film'], xdccEu: true, search: false, hasNickServPassword: false }];
      }
      return undefined;
    });
    renderAt('/networks');
    expect((await screen.findByText('irc.example.org')).closest('a')?.getAttribute('href')).toBe('/networks/s1');
    expect(await screen.findByText('Example')).toBeTruthy();
    expect(screen.getByText('#example #example-film')).toBeTruthy();
    expect(screen.getByText(/NickServ password: not set/)).toBeTruthy();

    fireEvent.change(screen.getByLabelText('Server of the new network'), { target: { value: 'ircs://irc.example.net' } });
    fireEvent.click(screen.getByText('Add server'));
    await vi.waitFor(() => {
      const post = fetchMock.mock.calls.find(([url, init]) => url === '/api/v1/servers' && init?.method === 'POST');
      expect(JSON.parse(String(post?.[1]?.body))).toEqual({ name: 'ircs://irc.example.net' });
    });
  });
});

describe('ChannelsPage', () => {
  const channels = [
    { guid: 'c1', serverGuid: 's1', name: '#example', enabled: true, connected: true, userCount: 214, topic: 'Welcome to #example', errorCode: null, botCount: 31, askForVersion: false },
    { guid: 'c2', serverGuid: 's1', name: '#example-vip', enabled: true, connected: false, userCount: 0, topic: null, errorCode: 474, botCount: 0, askForVersion: false },
  ];

  it('lists the channels of a server and disables one', async () => {
    const fetchMock = mockApi((method, path, body) => {
      if (path === '/servers') return [server];
      if (path === '/channels?server=s1') return channels;
      if (path === '/channels/c1' && method === 'PUT') return { ...channels[0], ...(body as object) };
      return undefined;
    });
    renderAt('/networks/s1');
    expect(await screen.findByText('#example')).toBeTruthy();
    expect(screen.getByText('214')).toBeTruthy();
    expect(screen.getByText('Welcome to #example')).toBeTruthy();
    expect(screen.getByTitle('Not joined: banned')).toBeTruthy();

    fireEvent.click(screen.getAllByTitle('Enabled: click to disable')[0]);
    await vi.waitFor(() => {
      const put = fetchMock.mock.calls.find(([url, init]) => url === '/api/v1/channels/c1' && init?.method === 'PUT');
      expect(JSON.parse(String(put?.[1]?.body))).toEqual({ enabled: false });
    });
  });

  it('deletes a channel only when confirmed', async () => {
    const fetchMock = mockApi((method, path) => {
      if (path === '/servers') return [server];
      if (path === '/channels?server=s1') return channels;
      if (path === '/channels/c2' && method === 'DELETE') return {};
      return undefined;
    });
    renderAt('/networks/s1');
    // the server in the heading, as Sonarr's pages name what they show
    expect(await screen.findByText('irc.example.org:6667', { exact: false })).toBeTruthy();
    fireEvent.click((await screen.findAllByTitle('Delete'))[1]);
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Delete Channel')).toBeTruthy();
    expect(within(dialog).getByText("Are you sure you want to leave and delete the channel '#example-vip'?")).toBeTruthy();
    fireEvent.click(within(dialog).getByText('Cancel'));
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'DELETE')).toBe(false);

    fireEvent.click(screen.getAllByTitle('Delete')[1]);
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Delete' }));
    await vi.waitFor(() =>
      expect(fetchMock.mock.calls.some(([url, init]) => url === '/api/v1/channels/c2' && init?.method === 'DELETE')).toBe(true)
    );
  });
});
