// What the Stats page draws, from the samples of GET /stats: the ranges, the times
// XG was off, the download speed and the GB per day, the networks' segments and the
// tiles. Times are milliseconds; days are local days.
import { filesize } from 'filesize';
import { Stats, StatsSample } from 'Api/types';
import { DEFAULT_DATE_FORMATS, DateFormats } from 'Utilities/Date/dateFormats';
import { formatDate, formatShortWeekday } from 'Utilities/Date/dateParts';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatTime from 'Utilities/Date/formatTime';

export type StatsRange = 'day' | 'week' | 'month';

export const RANGES: { key: StatsRange; label: string }[] = [
  { key: 'day', label: 'Day' },
  { key: 'week', label: 'Week' },
  { key: 'month', label: 'Month' },
];

export function isStatsRange(value: string | null): value is StatsRange {
  return RANGES.some((range) => range.key === value);
}

export interface Bounds {
  range: StatsRange;
  // what is asked for: from, to (now)
  from: number;
  to: number;
  // what the time axes show: the last 24 hours, or whole days up to the end of today
  axisMin: number;
  axisMax: number;
}

const HOUR = 60 * 60 * 1000;

function startOfDay(time: number, days = 0) {
  const date = new Date(time);

  return new Date(date.getFullYear(), date.getMonth(), date.getDate() + days).getTime();
}

export function rangeBounds(range: StatsRange, now: number): Bounds {
  if (range === 'day') {
    return { range, from: now - 24 * HOUR, to: now, axisMin: now - 24 * HOUR, axisMax: now };
  }

  // today and the 6 (29) days before it
  const from = startOfDay(now, range === 'week' ? -6 : -29);

  return { range, from, to: now, axisMin: from, axisMax: startOfDay(now, 1) };
}

// A sample comes every interval while XG runs; more than 1.5 of them without one is
// time XG was off
const GAP_FACTOR = 1.5;

export interface Sample {
  time: number;
  sample: StatsSample;
}

export function firstSampleOf(stats: Stats): number | null {
  return stats.firstSample ? Date.parse(stats.firstSample) : null;
}

export function samplesOf(stats: Stats): Sample[] {
  return stats.samples.map((sample) => ({ time: Date.parse(sample.time), sample }));
}

function isGap(from: number, to: number, intervalMs: number) {
  return to - from > GAP_FACTOR * intervalMs;
}

// The times without samples, as [start, end]: before the first, between two, after the last.
// Before the first sample ever XG was not off, it was not sampling yet: no gap there.
export function findGaps(
  times: number[],
  from: number,
  to: number,
  intervalMs: number,
  firstSample: number | null
): [number, number][] {
  if (firstSample === null || firstSample > to) {
    return [];
  }

  const start = Math.max(from, firstSample);

  if (times.length === 0) {
    return [[start, to]];
  }

  const gaps: [number, number][] = [];
  let previous = start;

  times.forEach((time) => {
    if (isGap(previous, time, intervalMs)) {
      gaps.push([previous, time]);
    }

    previous = time;
  });

  if (isGap(previous, to, intervalMs)) {
    gaps.push([previous, to]);
  }

  return gaps;
}

export interface Point {
  x: number;
  y: number | null;
}

// A value per sample, with a point without a value in every gap so that the line stops there
export function series(samples: Sample[], intervalMs: number, value: (sample: StatsSample) => number): Point[] {
  const points: Point[] = [];

  samples.forEach(({ time, sample }, i) => {
    const before = samples[i - 1];

    if (before && isGap(before.time, time, intervalMs)) {
      points.push({ x: (before.time + time) / 2, y: null });
    }

    points.push({ x: time, y: value(sample) });
  });

  return points;
}

const MB = 1000 * 1000;
const GB = 1000 * MB;

// MB/s of every 5-minute sample: its bytes over the interval
export function speedSeries(samples: Sample[], intervalSeconds: number): Point[] {
  return series(samples, intervalSeconds * 1000, (sample) => sample.bytesReceived / intervalSeconds / MB);
}

// GB per local day, at the middle of the day; a day without samples has no bar
export function dailyDownloads(samples: Sample[], axisMin: number, axisMax: number): Point[] {
  const days: Point[] = [];

  for (let day = axisMin, i = 1; day < axisMax; i++) {
    const next = startOfDay(axisMin, i);
    const inDay = samples.filter((s) => s.time >= day && s.time < next);

    days.push({
      x: (day + next) / 2,
      y: inDay.length === 0 ? null : inDay.reduce((sum, s) => sum + s.sample.bytesReceived, 0) / GB,
    });
    day = next;
  }

  return days;
}

export interface NetworkRow {
  guid: string;
  label: string;
}

export interface NetworkSegment {
  guid: string;
  label: string;
  connected: boolean;
  start: number;
  end: number;
}

// A row per network (named as in its latest sample) and its segments: a sample holds
// until the next one, or for an interval before a gap; samples in a row of the same
// state are one segment. A network missing from a sample was disabled: no segment.
export function networkSegments(samples: Sample[], to: number, intervalMs: number) {
  const names = new Map<string, string>();

  samples.forEach(({ sample }) =>
    sample.networks.forEach((network) => names.set(network.guid, network.name || network.guid))
  );

  // the same name twice: told apart
  const rows: NetworkRow[] = [];
  const labels = new Map<string, string>();

  names.forEach((name, guid) => {
    let label = name;

    for (let n = 2; rows.some((row) => row.label === label); n++) {
      label = `${name} (${n})`;
    }

    rows.push({ guid, label });
    labels.set(guid, label);
  });

  const segments: NetworkSegment[] = [];
  const open = new Map<string, NetworkSegment>();

  samples.forEach(({ time, sample }, i) => {
    const next = samples[i + 1];
    const end = next && !isGap(time, next.time, intervalMs) ? next.time : Math.min(time + intervalMs, Math.max(to, time));

    sample.networks.forEach((network) => {
      const current = open.get(network.guid);

      if (current && current.connected === network.connected && current.end === time) {
        current.end = end;
        return;
      }

      const segment = {
        guid: network.guid,
        label: labels.get(network.guid) as string,
        connected: network.connected,
        start: time,
        end,
      };

      segments.push(segment);
      open.set(network.guid, segment);
    });
  });

  return { rows, segments };
}

export function formatDecimalBytes(bytes: number) {
  return String(filesize(bytes, { base: 10, round: 1 }));
}

export interface Summary {
  downloaded: number;
  // bytes per second while XG ran
  averageSpeed: number;
  networksConnected: number;
  networks: number;
  botsOnline: number;
  packets: number;
}

export function summarize(stats: Stats): Summary | null {
  const last = stats.samples[stats.samples.length - 1];

  if (!last) {
    return null;
  }

  const downloaded = stats.samples.reduce((sum, sample) => sum + sample.bytesReceived, 0);

  return {
    downloaded,
    averageSpeed: downloaded / (stats.samples.length * stats.intervalSeconds),
    networksConnected: last.networks.filter((network) => network.connected).length,
    networks: last.networks.length,
    botsOnline: last.botsOnline,
    packets: last.packets,
  };
}

const shortMonth = new Intl.DateTimeFormat('en', { month: 'short' });
const shortWeekday = new Intl.DateTimeFormat('en', { weekday: 'short' });

// The ticks of a time axis: every 3 hours of the last day, the middle of every day
// of a week or month (where its bar is)
export function timeTicks(bounds: Bounds): number[] {
  const ticks: number[] = [];

  if (bounds.range === 'day') {
    const first = new Date(bounds.axisMin);
    first.setMinutes(0, 0, 0);

    for (let hour = first.getHours() + 1; ; hour++) {
      const tick = new Date(first.getFullYear(), first.getMonth(), first.getDate(), hour).getTime();

      if (tick > bounds.axisMax) {
        break;
      }

      if (new Date(tick).getHours() % 3 === 0) {
        ticks.push(tick);
      }
    }

    return ticks;
  }

  for (let i = 0; ; i++) {
    const day = startOfDay(bounds.axisMin, i);

    if (day >= bounds.axisMax) {
      break;
    }

    ticks.push((day + startOfDay(bounds.axisMin, i + 1)) / 2);
  }

  return ticks;
}

// The time in the UI settings' format, whole hours as Sonarr's calendar has them ("5pm", "17:00")
export function formatTick(bounds: Bounds, value: number, formats: DateFormats = DEFAULT_DATE_FORMATS) {
  const date = new Date(value);

  if (bounds.range === 'day') {
    return formatTime(date, formats.timeFormat);
  }

  return bounds.range === 'week'
    ? `${shortWeekday.format(date)} ${date.getDate()}`
    : `${shortMonth.format(date)} ${date.getDate()}`;
}

// The time of a point in a tooltip: the short date too, unless the range is the last day
export function formatMoment(bounds: Bounds, value: number, formats: DateFormats = DEFAULT_DATE_FORMATS) {
  return bounds.range === 'day'
    ? formatTime(value, formats.timeFormat, { includeMinuteZero: true })
    : formatDateTime(value, formats.shortDateFormat, formats.timeFormat);
}

// The day of a bar: its weekday and short date ("Mon, Dec 21 2026")
export function formatDay(value: number, formats: DateFormats = DEFAULT_DATE_FORMATS) {
  const date = new Date(value);

  return `${formatShortWeekday(date)}, ${formatDate(date, formats.shortDateFormat)}`;
}
