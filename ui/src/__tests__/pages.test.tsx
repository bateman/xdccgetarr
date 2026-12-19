import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppRoutes, createQueryClient } from 'App/App';
import { formatBytes, formatDuration, formatSpeed, percent } from 'Utilities/Number/format';

type Handler = (method: string, path: string, body?: unknown) => unknown;

function mockApi(handler: Handler) {
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const path = url.replace('/api/v1', '');
    const method = init?.method ?? 'GET';
    if (path === '/auth') return new Response(JSON.stringify({ loggedIn: true }), { status: 200 });
    const result = handler(method, path, init?.body ? JSON.parse(String(init.body)) : undefined);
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

afterEach(() => vi.unstubAllGlobals());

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
    expect(screen.getByText('1.0 GB')).toBeTruthy();
    const call = fetchMock.mock.calls.find(([url]) => String(url).startsWith('/api/v1/packets?'));
    expect(String(call?.[0])).toContain('term=example+2026');

    fireEvent.click(screen.getByTitle('Download'));
    await vi.waitFor(() =>
      expect(fetchMock.mock.calls.some(([url, init]) => url === '/api/v1/packets/p1' && init?.method === 'PUT')).toBe(true)
    );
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
    expect(screen.getByText('2.0 KB/s')).toBeTruthy();
    expect(screen.getByText('1m 30s')).toBeTruthy();
  });
});

describe('format', () => {
  it('formats sizes, speeds, durations and percentages', () => {
    expect(formatBytes(512)).toBe('512 B');
    expect(formatBytes(1536)).toBe('1.5 KB');
    expect(formatBytes(undefined)).toBe('');
    expect(formatSpeed(0)).toBe('');
    expect(formatDuration(3700)).toBe('1h 1m');
    expect(formatDuration(0)).toBe('');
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
  it('shows finished jobs, with the reason of a failed one', async () => {
    const fetchMock = mockApi((method, path) =>
      method === 'GET' && path.startsWith('/history?')
        ? {
            page: 1, pageSize: 50, totalRecords: 2, records: [
              { nzoId: 'a', name: 'Example.Show.1x01.mkv', category: 'sonarr', client: 'Sonarr', status: 'completed', size: 1073741824, completed: '2026-12-19T20:00:00Z' },
              { nzoId: 'b', name: 'Example.2026.mkv', category: 'radarr', client: null, status: 'failed', size: 0, completed: '2026-12-19T19:00:00Z', failMessage: 'The bot only offers passive DCC transfers' },
            ],
          }
        : undefined
    );
    renderAt('/activity/history');
    expect(await screen.findByText('Example.Show.1x01.mkv')).toBeTruthy();
    expect(screen.getByText('sonarr')).toBeTruthy();
    expect(screen.getByText('1.0 GB')).toBeTruthy();
    expect(screen.getByTitle('Completed')).toBeTruthy();
    expect(screen.getByTitle('Failed')).toBeTruthy();
    expect(screen.getByText('The bot only offers passive DCC transfers')).toBeTruthy();
    expect(String(fetchMock.mock.calls.find(([url]) => String(url).startsWith('/api/v1/history'))?.[0])).toContain('page=1');
  });
});

describe('EventsPage', () => {
  it('words the event types and names what they are about', async () => {
    mockApi((method, path) =>
      method === 'GET' && path.startsWith('/notifications?')
        ? {
            page: 1, pageSize: 50, totalRecords: 3, records: [
              { guid: 'n1', type: 'channelBanned', time: '2026-12-19T20:00:00Z', objectName1: '#example', parentName1: 'irc.example.org' },
              { guid: 'n2', type: 'packetCompleted', time: '2026-12-19T19:00:00Z', objectName1: 'Example.2026.mkv', parentName1: 'EX|Film|01' },
              { guid: 'n3', type: 'somethingNew', time: null },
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
  });
});

const config = {
  autoRegisterNickserv: false, elasticSearchHost: '', elasticSearchPort: 0,
  fileHandlers: [{ regex: '\\.rar$', process: { command: '/usr/bin/unrar', arguments: 'x %FILE%', next: null } }],
  ircNick: 'xg-example', ircPasswordSet: true, ircRegisterEmail: '', jabberPasswordSet: false, jabberServer: '', jabberUser: '',
  maxDownloadSpeedInKB: 0, readyPath: '/downloads/', tempPath: '/config/temp/', useElasticSearch: false, useJabberClient: false,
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
    expect(screen.queryByLabelText('Jabber')).toBeNull();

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
    const confirm = vi.fn(() => false);
    vi.stubGlobal('confirm', confirm);
    renderAt('/networks/s1');
    fireEvent.click((await screen.findAllByTitle('Delete'))[1]);
    expect(confirm).toHaveBeenCalledWith('Leave and delete the channel #example-vip?');
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'DELETE')).toBe(false);

    confirm.mockReturnValue(true);
    fireEvent.click(screen.getAllByTitle('Delete')[1]);
    await vi.waitFor(() =>
      expect(fetchMock.mock.calls.some(([url, init]) => url === '/api/v1/channels/c2' && init?.method === 'DELETE')).toBe(true)
    );
  });
});
