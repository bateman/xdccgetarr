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
