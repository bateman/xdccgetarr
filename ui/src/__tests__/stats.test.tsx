import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, within } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { Stats, StatsSample } from 'Api/types';
import { createQueryClient, ROUTES } from 'App/App';
import {
  dailyDownloads,
  findGaps,
  formatDay,
  formatMoment,
  formatTick,
  networkSegments,
  rangeBounds,
  samplesOf,
  speedSeries,
  summarize,
} from 'System/Stats/statsData';
import { gapLabel } from 'System/Stats/chartOptions';
import { DEFAULT_DATE_FORMATS } from 'Utilities/Date/dateFormats';
import { gapAt } from 'System/Stats/gapsPlugin';

// jsdom has no canvas: a chart is its data, to read what it would draw
vi.mock('react-chartjs-2', () => {
  const chart =
    (type: string) =>
    ({ data, 'aria-label': label }: { data: unknown; 'aria-label'?: string }) => (
      <div role="img" aria-label={label} data-type={type} data-chart={JSON.stringify(data)} />
    );

  return { Bar: chart('bar'), Line: chart('line') };
});

const MINUTE = 60 * 1000;
const HOUR = 60 * MINUTE;
const INTERVAL = 5 * MINUTE;
const DAY = 24 * 60 * MINUTE;
const T0 = Date.parse('2026-12-20T00:00:00Z');

function sample(minutes: number, networks: [string, boolean][], bytesReceived = 300_000_000): StatsSample {
  return {
    time: new Date(T0 + minutes * MINUTE).toISOString(),
    bytesReceived,
    botsOnline: 40 + minutes / 5,
    packets: 3000,
    networks: networks.map(([guid, connected]) => ({ guid, name: `irc.${guid}`, connected })),
  };
}

function stats(samples: StatsSample[]): Stats {
  return { from: '2026-12-19T00:00:00Z', to: '2026-12-20T12:00:00Z', intervalSeconds: 300, firstSample: samples[0]?.time ?? null, samples };
}

describe('statsData', () => {
  it('finds the times without samples: before, between and after them', () => {
    const times = [10, 15, 20, 60, 65].map((m) => T0 + m * MINUTE);
    expect(findGaps(times, T0, T0 + 100 * MINUTE, INTERVAL, T0 - DAY)).toEqual([
      [T0, T0 + 10 * MINUTE],
      [T0 + 20 * MINUTE, T0 + 60 * MINUTE],
      [T0 + 65 * MINUTE, T0 + 100 * MINUTE],
    ]);
    // a sample late by a bit is no gap
    expect(findGaps([T0 + 7 * MINUTE], T0, T0 + 14 * MINUTE, INTERVAL, T0 - DAY)).toEqual([]);
    expect(findGaps([], T0, T0 + 60 * MINUTE, INTERVAL, T0 - DAY)).toEqual([[T0, T0 + 60 * MINUTE]]);
  });

  it('finds no gap before the first sample ever', () => {
    const times = [10, 15].map((m) => T0 + m * MINUTE);
    // the first sample in the range is the first ever: XG was not off before it
    expect(findGaps(times, T0, T0 + 30 * MINUTE, INTERVAL, times[0])).toEqual([[T0 + 15 * MINUTE, T0 + 30 * MINUTE]]);
    // none ever, or the first after the range
    expect(findGaps([], T0, T0 + 60 * MINUTE, INTERVAL, null)).toEqual([]);
    expect(findGaps([], T0, T0 + 60 * MINUTE, INTERVAL, T0 + 2 * DAY)).toEqual([]);
    // the first ever in the range but outside these samples: off from it on
    expect(findGaps([], T0, T0 + 60 * MINUTE, INTERVAL, T0 + 20 * MINUTE)).toEqual([[T0 + 20 * MINUTE, T0 + 60 * MINUTE]]);
  });

  it('names the start and end of the band under the pointer', () => {
    const ranges: [number, number][] = [
      [T0, T0 + 10 * MINUTE],
      [T0 + 20 * MINUTE, T0 + 60 * MINUTE],
    ];
    expect(gapAt(ranges, T0 + 30 * MINUTE)).toEqual(ranges[1]);
    expect(gapAt(ranges, T0 + 15 * MINUTE)).toBeUndefined();
    const bounds = rangeBounds('week', T0 + DAY);
    expect(gapLabel(bounds, ranges[1], DEFAULT_DATE_FORMATS)).toMatch(/^XG off: Dec 20 2026 .+ – Dec 20 2026 .+$/);
  });

  it('writes the times and days in the formats of Settings › UI', () => {
    const formats = { shortDateFormat: 'YYYY-MM-DD', longDateFormat: 'dddd, D MMMM YYYY', timeFormat: 'h(:mm)a', showRelativeDates: true };
    // local times: the test holds in every time zone
    const afternoon = new Date(2026, 11, 20, 15, 0).getTime();
    const day = rangeBounds('day', afternoon + HOUR);
    const week = rangeBounds('week', afternoon + DAY);
    // the axis: whole hours as Sonarr's calendar ("3pm"), or on 24 hours by default
    expect(formatTick(day, afternoon, formats)).toBe('3pm');
    expect(formatTick(day, afternoon, DEFAULT_DATE_FORMATS)).toBe('15:00');
    // a tooltip: the time of the last day, the short date and the time of a week or month
    expect(formatMoment(day, afternoon + 5 * MINUTE, formats)).toBe('3:05pm');
    expect(formatMoment(day, afternoon, formats)).toBe('3:00pm');
    expect(formatMoment(week, afternoon, formats)).toBe('2026-12-20 3:00pm');
    expect(formatMoment(week, afternoon, DEFAULT_DATE_FORMATS)).toBe('Dec 20 2026 15:00');
    expect(formatDay(afternoon, formats)).toBe('Sun, 2026-12-20');
    expect(formatDay(afternoon, DEFAULT_DATE_FORMATS)).toBe('Sun, Dec 20 2026');
    expect(gapLabel(week, [afternoon, afternoon + HOUR], formats)).toBe('XG off: 2026-12-20 3:00pm – 2026-12-20 4:00pm');
  });

  it('turns the bytes of a sample into MB/s, and stops the line in a gap', () => {
    const points = speedSeries(samplesOf(stats([sample(0, []), sample(5, []), sample(60, [], 150_000_000)])), 300);
    expect(points.map((p) => p.y)).toEqual([1, 1, null, 0.5]);
  });

  it('merges the samples of a network in the same state, breaks on a gap and while disabled', () => {
    const { rows, segments } = networkSegments(
      samplesOf(
        stats([
          sample(0, [['a', true], ['b', true]]),
          sample(5, [['a', true], ['b', false]]),
          sample(10, [['a', true], ['b', false]]),
          // b disabled
          sample(15, [['a', true]]),
          sample(20, [['a', true], ['b', true]]),
          // XG off from 20 to 60
          sample(60, [['a', true], ['b', true]]),
        ])
      ),
      T0 + 62 * MINUTE,
      INTERVAL
    );
    const at = (m: number) => T0 + m * MINUTE;
    expect(rows).toEqual([
      { guid: 'a', label: 'irc.a' },
      { guid: 'b', label: 'irc.b' },
    ]);
    expect(segments.map(({ guid, connected, start, end }) => [guid, connected, start, end])).toEqual([
      ['a', true, at(0), at(25)],
      ['b', true, at(0), at(5)],
      ['b', false, at(5), at(15)],
      ['b', true, at(20), at(25)],
      ['a', true, at(60), at(62)],
      ['b', true, at(60), at(62)],
    ]);
  });

  it('sums the GB of every local day, none for a day without samples', () => {
    const bounds = rangeBounds('week', new Date(2026, 11, 20, 15).getTime());
    expect(new Date(bounds.from)).toEqual(new Date(2026, 11, 14));
    expect(new Date(bounds.axisMax)).toEqual(new Date(2026, 11, 21));
    const day = (d: number, h: number) => new Date(2026, 11, d, h).toISOString();
    const samples = samplesOf(
      stats([
        { ...sample(0, []), time: day(14, 1), bytesReceived: 2_000_000_000 },
        { ...sample(0, []), time: day(14, 23), bytesReceived: 500_000_000 },
        { ...sample(0, []), time: day(20, 9), bytesReceived: 0 },
      ])
    );
    const days = dailyDownloads(samples, bounds.axisMin, bounds.axisMax);
    expect(days.map((d) => d.y)).toEqual([2.5, null, null, null, null, null, 0]);
    expect(new Date(days[0].x)).toEqual(new Date(2026, 11, 14, 12));
  });

  it('sums up the range and the latest sample', () => {
    expect(summarize(stats([]))).toBeNull();
    expect(summarize(stats([sample(0, [['a', true]]), sample(5, [['a', true], ['b', false]], 0)]))).toEqual({
      downloaded: 300_000_000,
      averageSpeed: 500_000,
      networksConnected: 1,
      networks: 2,
      botsOnline: 41,
      packets: 3000,
    });
  });
});

describe('StatsPage', () => {
  afterEach(() => vi.unstubAllGlobals());

  function mockStats(answer: (url: URL) => Response) {
    const fetchMock = vi.fn(async (url: string) => {
      const parsed = new URL(url, 'http://localhost');
      if (parsed.pathname === '/api/v1/auth') return new Response(JSON.stringify({ loggedIn: true }));
      if (parsed.pathname === '/api/v1/stats') return answer(parsed);
      if (parsed.pathname === '/api/v1/health') return new Response('[]');
      return new Response(JSON.stringify({ message: 'not found' }), { status: 404 });
    });
    vi.stubGlobal('fetch', fetchMock);
    return fetchMock;
  }

  const statsRequests = (fetchMock: ReturnType<typeof mockStats>) =>
    fetchMock.mock.calls
      .map(([url]) => new URL(String(url), 'http://localhost'))
      .filter((url) => url.pathname === '/api/v1/stats');

  function renderAt(path: string) {
    const router = createMemoryRouter(ROUTES, { initialEntries: [path] });
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={router} />
      </QueryClientProvider>
    );
    return router;
  }

  const answer = stats([
    sample(0, [['a', true], ['b', true]]),
    sample(5, [['a', true], ['b', false]], 600_000_000),
  ]);

  it('shows the tiles and the charts of the last day', async () => {
    const fetchMock = mockStats(() => new Response(JSON.stringify(answer)));
    renderAt('/system/stats');

    expect(await screen.findByText('900 MB')).toBeTruthy();
    const tile = (label: string) => screen.getByText(label, { selector: 'div' }).parentElement?.textContent;
    expect(tile('Downloaded')).toContain('900 MB');
    expect(tile('Average Speed')).toContain('1.5 MB/s');
    expect(tile('Networks Connected')).toContain('1 / 2');
    expect(tile('Bots Online')).toContain('41');
    expect(tile('Packets Known')).toContain('3,000');

    const [request] = statsRequests(fetchMock);
    const from = Number(request.searchParams.get('from'));
    const to = Number(request.searchParams.get('to'));
    expect(to - from).toBe(24 * 60 * 60);

    // MB/s per sample on the day
    const speed = screen.getByRole('img', { name: 'Download speed' });
    expect(speed.getAttribute('data-type')).toBe('line');
    expect(JSON.parse(speed.getAttribute('data-chart')!).datasets[0].data.map((p: { y: number }) => p.y)).toEqual([1, 2]);

    // a row per network, green and red segments
    const networks = JSON.parse(screen.getByRole('img', { name: 'Networks connected over time' }).getAttribute('data-chart')!);
    expect(networks.labels).toEqual(['irc.a', 'irc.b']);
    expect(networks.datasets.map((d: { label: string; data: unknown[] }) => [d.label, d.data.length])).toEqual([
      ['Connected', 2],
      ['Down', 1],
    ]);

    expect(screen.getByRole('img', { name: 'Bots Online' })).toBeTruthy();
    expect(screen.getByRole('img', { name: 'Packets Known' })).toBeTruthy();
  });

  it('asks for a week from the range selector, as GB per day', async () => {
    const fetchMock = mockStats(() => new Response(JSON.stringify(answer)));
    const router = renderAt('/system/stats');
    await screen.findByText('900 MB');

    const ranges = screen.getByRole('group', { name: 'Range' });
    expect(within(ranges).getByRole('button', { name: 'Day' }).getAttribute('aria-pressed')).toBe('true');
    fireEvent.click(within(ranges).getByRole('button', { name: 'Week' }));

    expect(await screen.findByRole('img', { name: 'Downloaded per day' })).toBeTruthy();
    expect(router.state.location.search).toBe('?range=week');
    const week = statsRequests(fetchMock).at(-1)!;
    const days = (Number(week.searchParams.get('to')) - Number(week.searchParams.get('from'))) / 86400;
    expect(days).toBeGreaterThan(6);
    expect(days).toBeLessThanOrEqual(7);
  });

  it('draws no XG off before the first sample ever', async () => {
    mockStats(() => new Response(JSON.stringify(stats([]))));
    renderAt('/system/stats');
    await screen.findByText(/No samples in this range/);
    expect(screen.queryByText('XG off')).toBeNull();
  });

  it('keys the XG off bands after the first sample', async () => {
    mockStats(() => new Response(JSON.stringify(answer)));
    renderAt('/system/stats');
    await screen.findByText('900 MB');
    expect(screen.getAllByText('XG off').length).toBeGreaterThan(0);
  });

  it('says when there are no samples yet', async () => {
    mockStats(() => new Response(JSON.stringify(stats([]))));
    renderAt('/system/stats?range=month');
    expect(await screen.findByText(/No samples in this range/)).toBeTruthy();
    expect(screen.getByText('No network was enabled in this range.')).toBeTruthy();
  });

  it('shows why the stats could not be loaded', async () => {
    mockStats(() => new Response(JSON.stringify({ message: 'the range must not be longer than 35 days' }), { status: 400 }));
    renderAt('/system/stats');
    expect(await screen.findByText(/Could not load the stats: the range must not be longer than 35 days/)).toBeTruthy();
  });
});
