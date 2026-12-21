import { afterEach, describe, expect, it, vi } from 'vitest';
import { dailyDownloads, formatTick, rangeBounds, Sample, timeTicks } from 'System/Stats/statsData';
import { DEFAULT_DATE_FORMATS } from 'Utilities/Date/dateFormats';
import { formatDate, getTimeZone, partsOf, setTimeZone, startOfDay, zonedTime } from 'Utilities/Date/dateParts';
import formatTime from 'Utilities/Date/formatTime';
import getRelativeDate from 'Utilities/Date/getRelativeDate';
import { StatsSample } from 'Api/types';

const HOUR = 60 * 60 * 1000;
const utc = (iso: string) => Date.parse(iso);
const iso = (time: number) => new Date(time).toISOString();

// Rome's DST: 28 March 2027 02:00 CET to 03:00 CEST (a 23-hour day), 25 October 2026
// 03:00 CEST back to 02:00 CET (a 25-hour day); both at 01:00 UTC
describe('the time zone of Settings › UI', () => {
  afterEach(() => {
    setTimeZone('');
    vi.restoreAllMocks();
  });

  it('formats every date in it', () => {
    const time = utc('2020-02-03T17:30:00Z');

    setTimeZone('Asia/Tokyo');
    expect(formatDate(time, 'dddd, D MMMM YYYY HH:mm')).toBe('Tuesday, 4 February 2020 02:30');
    setTimeZone('America/New_York');
    expect(formatDate(time, 'dddd, D MMMM YYYY h:mma')).toBe('Monday, 3 February 2020 12:30pm');
    // a half-hour zone: 12:00 UTC is 17:30, so h(:mm)a keeps its minutes
    setTimeZone('Asia/Kolkata');
    expect(formatTime(utc('2020-02-03T12:00:00Z'), 'h(:mm)a')).toBe('5:30pm');
    setTimeZone('UTC');
    expect(formatTime(utc('2020-02-03T12:00:00Z'), 'h(:mm)a')).toBe('12pm');
  });

  it("counts Today and Yesterday by its midnight, not the browser's", () => {
    // 22:00 and 23:30 UTC of 20 December: the same day in UTC, two days in Rome
    const now = new Date(utc('2026-12-20T23:30:00Z'));
    const date = iso(utc('2026-12-20T22:00:00Z'));
    const options = { date, shortDateFormat: 'MMM D YYYY', showRelativeDates: true, timeFormat: 'HH:mm', includeTime: true, now };

    setTimeZone('UTC');
    expect(getRelativeDate(options)).toBe('Today at 22:00');
    setTimeZone('Europe/Rome');
    expect(getRelativeDate(options)).toBe('Yesterday at 23:00');
  });

  it("is the browser's with System default, or for a zone the browser does not know", () => {
    const time = utc('2026-07-01T09:15:00Z');
    const local = new Date(time);

    expect(getTimeZone()).toBe('');
    expect(partsOf(time)).toMatchObject({ day: local.getDate(), hour: local.getHours(), minute: local.getMinutes() });

    const error = vi.spyOn(console, 'error').mockImplementation(() => {});
    setTimeZone('Mars/Olympus');
    expect(getTimeZone()).toBe('');
    expect(error).toHaveBeenCalled();
  });

  it('finds the midnight of a day of a DST change', () => {
    setTimeZone('Europe/Rome');

    // spring: midnight is CET, the next one CEST, 23 hours later
    const spring = startOfDay(utc('2027-03-28T12:00:00Z'));
    expect(iso(spring)).toBe('2027-03-27T23:00:00.000Z');
    expect(iso(startOfDay(spring, 1))).toBe('2027-03-28T22:00:00.000Z');
    expect(startOfDay(spring, 1) - spring).toBe(23 * HOUR);

    // autumn: 25 hours
    const autumn = startOfDay(utc('2026-10-25T12:00:00Z'));
    expect(iso(autumn)).toBe('2026-10-24T22:00:00.000Z');
    expect(iso(startOfDay(autumn, 1))).toBe('2026-10-25T23:00:00.000Z');
    expect(startOfDay(autumn, 1) - autumn).toBe(25 * HOUR);

    // the zone's day: 23:30 UTC of the 28th is already the 29th in Rome
    expect(iso(startOfDay(utc('2027-03-28T23:30:00Z')))).toBe('2027-03-28T22:00:00.000Z');
  });

  it('takes the wall clock of a DST gap or overlap as the zone does', () => {
    // 02:00 of 28 March 2027 never happens in Rome: the clock goes on at 03:00 CEST
    expect(iso(zonedTime(2027, 3, 28, 2, 'Europe/Rome'))).toBe('2027-03-28T01:00:00.000Z');
    expect(iso(zonedTime(2027, 3, 28, 3, 'Europe/Rome'))).toBe('2027-03-28T01:00:00.000Z');
    // 02:00 of 25 October 2026 comes twice: the first, CEST
    expect(iso(zonedTime(2026, 10, 25, 2, 'Europe/Rome'))).toBe('2026-10-25T00:00:00.000Z');
    // Santiago skips its midnight (00:00 to 01:00 on 5 September 2027): the day starts at 01:00
    expect(iso(zonedTime(2027, 9, 5, 0, 'America/Santiago'))).toBe('2027-09-05T04:00:00.000Z');
  });

  it("puts the Stats page's 3-hour marks on the wall clock around a DST change", () => {
    setTimeZone('Europe/Rome');
    const hours = (ticks: number[]) => ticks.map((tick) => formatTime(tick, 'HH:mm'));

    // the last 24 hours up to noon (CEST) of 28 March 2027
    const spring = rangeBounds('day', utc('2027-03-28T10:00:00Z'));
    const springTicks = timeTicks(spring);
    expect(hours(springTicks)).toEqual(['12:00', '15:00', '18:00', '21:00', '00:00', '03:00', '06:00', '09:00', '12:00']);
    // 00:00 CET and 03:00 CEST are 2 hours apart
    expect(springTicks[5] - springTicks[4]).toBe(2 * HOUR);

    const autumn = rangeBounds('day', utc('2026-10-25T11:00:00Z'));
    const autumnTicks = timeTicks(autumn);
    expect(hours(autumnTicks)).toEqual(['15:00', '18:00', '21:00', '00:00', '03:00', '06:00', '09:00', '12:00']);
    expect(autumnTicks[4] - autumnTicks[3]).toBe(4 * HOUR);

    // a half-hour zone gets its own whole hours
    setTimeZone('Asia/Kolkata');
    const kolkata = timeTicks(rangeBounds('day', utc('2027-03-28T10:00:00Z')));
    expect(hours(kolkata).slice(0, 2)).toEqual(['18:00', '21:00']);
    expect(iso(kolkata[0])).toBe('2027-03-27T12:30:00.000Z');

    // Havana goes back from 01:00 to 00:00 (1 November 2026): one 00:00 mark, not two
    setTimeZone('America/Havana');
    const havana = hours(timeTicks(rangeBounds('day', utc('2026-11-01T18:00:00Z'))));
    expect(havana.filter((hour) => hour === '00:00')).toHaveLength(1);
  });

  it("starts the Stats page's days at the zone's midnight, a DST day too", () => {
    setTimeZone('Europe/Rome');

    // the week up to the evening of 30 March 2027 (Rome): 24 to 30 March, the 28th of 23 hours
    const week = rangeBounds('week', utc('2027-03-30T19:00:00Z'));
    expect(iso(week.from)).toBe('2027-03-23T23:00:00.000Z');
    expect(iso(week.axisMax)).toBe('2027-03-30T22:00:00.000Z');

    const ticks = timeTicks(week);
    expect(ticks.map((tick) => formatTick(week, tick, DEFAULT_DATE_FORMATS))).toEqual([
      'Wed 24',
      'Thu 25',
      'Fri 26',
      'Sat 27',
      'Sun 28',
      'Mon 29',
      'Tue 30',
    ]);
    // the middle of the 23-hour day
    expect(iso(ticks[4])).toBe('2027-03-28T10:30:00.000Z');

    // 22:30 UTC of the 28th is 00:30 of the 29th in Rome: that day's bar
    const sample = (time: string, bytes: number): Sample => ({
      time: utc(time),
      sample: { time, bytesReceived: bytes } as StatsSample,
    });
    const days = dailyDownloads(
      [sample('2027-03-28T21:30:00Z', 1e9), sample('2027-03-28T22:30:00Z', 2e9)],
      week.axisMin,
      week.axisMax
    );
    expect(days.map((day) => day.y)).toEqual([null, null, null, null, 1, 2, null]);

    const month = rangeBounds('month', utc('2027-03-30T19:00:00Z'));
    expect(formatTick(month, timeTicks(month)[0], DEFAULT_DATE_FORMATS)).toBe('Mar 1');
  });
});
