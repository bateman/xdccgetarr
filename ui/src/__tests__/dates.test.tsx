import { render, screen } from '@testing-library/react';
import React from 'react';
import { describe, expect, it } from 'vitest';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import { DEFAULT_UI_SETTINGS, UiSettingsContext } from 'Settings/UI/uiSettings';
import { formatDate } from 'Utilities/Date/dateParts';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatTime from 'Utilities/Date/formatTime';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';
import getRelativeDate from 'Utilities/Date/getRelativeDate';

// local times, so the test holds in every time zone; "now" is Sunday, December 20 2026
const now = new Date(2026, 11, 20, 15, 0);
const at = (day: number, hours: number, minutes: number, seconds = 0) =>
  new Date(2026, 11, day, hours, minutes, seconds).toISOString();
const defaults = { shortDateFormat: 'MMM D YYYY', showRelativeDates: true, timeFormat: 'HH:mm', timeForToday: true, now };

describe('formatDate', () => {
  // Sonarr's sample day for its choices: Tuesday, March 25 2014
  const sample = new Date(2014, 2, 25, 17, 5, 9);

  it('writes every short date format of Settings › UI', () => {
    expect(formatDate(sample, 'MMM D YYYY')).toBe('Mar 25 2014');
    expect(formatDate(sample, 'DD MMM YYYY')).toBe('25 Mar 2014');
    expect(formatDate(sample, 'MM/D/YYYY')).toBe('03/25/2014');
    expect(formatDate(sample, 'MM/DD/YYYY')).toBe('03/25/2014');
    expect(formatDate(sample, 'DD/MM/YYYY')).toBe('25/03/2014');
    expect(formatDate(sample, 'YYYY-MM-DD')).toBe('2014-03-25');
    // single digits: D and M without the zero, DD and MM with it
    expect(formatDate(new Date(2026, 0, 3), 'MM/D/YYYY')).toBe('01/3/2026');
    expect(formatDate(new Date(2026, 0, 3), 'DD/MM/YYYY')).toBe('03/01/2026');
  });

  it('writes both long date formats', () => {
    expect(formatDate(sample, 'dddd, MMMM D YYYY')).toBe('Tuesday, March 25 2014');
    expect(formatDate(sample, 'dddd, D MMMM YYYY')).toBe('Tuesday, 25 March 2014');
  });

  it('writes the hours both ways', () => {
    expect(formatDate(sample, 'HH:mm:ss')).toBe('17:05:09');
    expect(formatDate(sample, 'h:mma')).toBe('5:05pm');
    expect(formatDate(new Date(2014, 2, 25, 0, 30), 'h:mma')).toBe('12:30am');
    expect(formatDate(new Date(2014, 2, 25, 12, 0), 'h:mma')).toBe('12:00pm');
    expect(formatDate(new Date(2014, 2, 25, 9, 0), 'HH:mm')).toBe('09:00');
  });
});

describe('formatTime', () => {
  const half = new Date(2026, 11, 20, 17, 30, 12);
  const whole = new Date(2026, 11, 20, 17, 0, 0);

  it("writes Sonarr's 12-hour time without :00, unless asked", () => {
    expect(formatTime(half, 'h(:mm)a')).toBe('5:30pm');
    expect(formatTime(whole, 'h(:mm)a')).toBe('5pm');
    expect(formatTime(whole, 'h(:mm)a', { includeMinuteZero: true })).toBe('5:00pm');
    expect(formatTime(half, 'h(:mm)a', { includeSeconds: true })).toBe('5:30:12pm');
  });

  it('writes the 24-hour time', () => {
    expect(formatTime(half, 'HH:mm')).toBe('17:30');
    expect(formatTime(whole, 'HH:mm')).toBe('17:00');
    expect(formatTime(half, 'HH:mm', { includeSeconds: true })).toBe('17:30:12');
  });

  it('writes nothing for a time not known', () => {
    expect(formatTime(null, 'HH:mm')).toBe('');
    expect(formatTime('not a date', 'HH:mm')).toBe('');
  });
});

describe('getRelativeDate', () => {
  it('shows the time for today, Yesterday, Tomorrow, else the date', () => {
    expect(getRelativeDate({ ...defaults, date: at(20, 14, 32) })).toBe('14:32');
    expect(getRelativeDate({ ...defaults, date: at(20, 0, 5) })).toBe('00:05');
    expect(getRelativeDate({ ...defaults, date: at(19, 23, 59) })).toBe('Yesterday');
    expect(getRelativeDate({ ...defaults, date: at(21, 9, 0) })).toBe('Tomorrow');
    expect(getRelativeDate({ ...defaults, date: at(13, 8, 0) })).toBe('Dec 13 2026');
    expect(getRelativeDate({ ...defaults, date: new Date(2025, 0, 3, 8, 0).toISOString() })).toBe('Jan 3 2025');
  });

  // Sonarr's isInNextWeek: a weekday only up to six days ahead, never for the past
  it('shows a weekday for the next week only; a day of the past week is a date, as Sonarr', () => {
    expect(getRelativeDate({ ...defaults, date: at(18, 8, 0) })).toBe('Dec 18 2026');
    expect(getRelativeDate({ ...defaults, date: at(15, 8, 0) })).toBe('Dec 15 2026');
    expect(getRelativeDate({ ...defaults, date: at(14, 8, 0) })).toBe('Dec 14 2026');
    expect(getRelativeDate({ ...defaults, date: at(22, 8, 0) })).toBe('Tuesday');
    expect(getRelativeDate({ ...defaults, date: at(26, 23, 59) })).toBe('Saturday');
    expect(getRelativeDate({ ...defaults, date: at(27, 0, 0) })).toBe('Dec 27 2026');
  });

  it('follows the short date and time formats', () => {
    const settings = { ...defaults, shortDateFormat: 'DD/MM/YYYY', timeFormat: 'h(:mm)a' };
    expect(getRelativeDate({ ...settings, date: at(20, 14, 0) })).toBe('2:00pm');
    expect(getRelativeDate({ ...settings, date: at(13, 8, 0) })).toBe('13/12/2026');
    expect(getRelativeDate({ ...settings, date: at(13, 8, 0), shortDateFormat: 'YYYY-MM-DD' })).toBe('2026-12-13');
  });

  it('shows the date instead of Yesterday or a weekday without relative dates; the time for today stays', () => {
    const absolute = { ...defaults, showRelativeDates: false };
    expect(getRelativeDate({ ...absolute, date: at(20, 14, 32) })).toBe('14:32');
    expect(getRelativeDate({ ...absolute, date: at(19, 23, 59) })).toBe('Dec 19 2026');
    expect(getRelativeDate({ ...absolute, date: at(15, 8, 0) })).toBe('Dec 15 2026');
    expect(getRelativeDate({ ...absolute, date: at(20, 14, 32), timeForToday: false })).toBe('Dec 20 2026');
  });

  it('adds the time when asked, as Sonarr', () => {
    const withTime = { ...defaults, timeForToday: false, includeTime: true };
    expect(getRelativeDate({ ...withTime, date: at(20, 9, 0) })).toBe('Today at 09:00');
    expect(getRelativeDate({ ...withTime, date: at(19, 9, 0) })).toBe('Yesterday at 09:00');
    expect(getRelativeDate({ ...withTime, date: at(22, 9, 0) })).toBe('Tuesday at 09:00');
    expect(getRelativeDate({ ...withTime, date: at(15, 9, 0) })).toBe('Dec 15 2026 09:00');
    expect(getRelativeDate({ ...withTime, date: at(1, 9, 0) })).toBe('Dec 1 2026 09:00');
  });

  it('shows nothing for a date that never happened', () => {
    expect(getRelativeDate({ ...defaults, date: null })).toBe('');
    expect(getRelativeDate({ ...defaults, date: 'not a date' })).toBe('');
  });
});

describe('formatDateTime', () => {
  it('writes the date and the time in the formats given, as Sonarr', () => {
    expect(formatDateTime(at(19, 9, 7), 'dddd, MMMM D YYYY', 'HH:mm')).toBe('Saturday, December 19 2026 09:07');
    expect(formatDateTime(at(19, 9, 7, 30), 'dddd, MMMM D YYYY', 'HH:mm', { includeSeconds: true })).toBe(
      'Saturday, December 19 2026 09:07:30'
    );
    expect(formatDateTime(at(19, 9, 0), 'dddd, D MMMM YYYY', 'h(:mm)a')).toBe('Saturday, 19 December 2026 9:00am');
    expect(formatDateTime(at(19, 21, 7), 'YYYY-MM-DD', 'h(:mm)a')).toBe('2026-12-19 9:07pm');
    expect(formatDateTime(undefined, 'MMM D YYYY', 'HH:mm')).toBe('');
  });

  it('names the day before the date with includeRelativeDay', () => {
    expect(formatDateTime(at(19, 9, 7), 'MMM D YYYY', 'HH:mm', { includeRelativeDay: true, now })).toBe(
      'Yesterday, Dec 19 2026 09:07'
    );
    expect(formatDateTime(at(20, 9, 7), 'MMM D YYYY', 'HH:mm', { includeRelativeDay: true, now })).toBe(
      'Today, Dec 20 2026 09:07'
    );
    expect(formatDateTime(at(10, 9, 7), 'MMM D YYYY', 'HH:mm', { includeRelativeDay: true, now })).toBe(
      'Dec 10 2026 09:07'
    );
  });
});

describe('formatTimeSpan', () => {
  it('writes hours, minutes and seconds, and the days before them', () => {
    expect(formatTimeSpan(90)).toBe('00:01:30');
    expect(formatTimeSpan(3700)).toBe('01:01:40');
    expect(formatTimeSpan(93780)).toBe('1d 02:03:00');
    expect(formatTimeSpan(2 * 86400 + 59.9)).toBe('2d 00:00:59');
  });

  it('writes nothing for a time not known', () => {
    expect(formatTimeSpan(0)).toBe('');
    expect(formatTimeSpan(-5)).toBe('');
    expect(formatTimeSpan(null)).toBe('');
  });
});

describe('RelativeDateCell', () => {
  const cells = (today: Date, old: Date) => (
    <table>
      <tbody>
        <tr>
          <RelativeDateCell date={today.toISOString()} />
          <RelativeDateCell date={old.toISOString()} />
          <RelativeDateCell date={null} />
        </tr>
      </tbody>
    </table>
  );

  it('shows the relative date with the whole one as its tooltip', () => {
    const today = new Date();
    today.setHours(8, 4, 0, 0);
    const old = new Date(2020, 1, 3, 10, 0);
    render(cells(today, old));
    const cell = screen.getByText('08:04');
    expect(cell.getAttribute('title')).toBe(formatDateTime(today, 'dddd, MMMM D YYYY', 'HH:mm'));
    expect(screen.getByText('Feb 3 2020').getAttribute('title')).toBe('Monday, February 3 2020 10:00');
    // no date: an empty cell, which keeps its column
    expect(document.querySelectorAll('td')[2].textContent).toBe('');
  });

  it('follows the UI settings', () => {
    const today = new Date();
    today.setHours(20, 4, 0, 0);
    const old = new Date(2020, 1, 3, 10, 0);
    render(
      <UiSettingsContext.Provider
        value={{
          ...DEFAULT_UI_SETTINGS,
          shortDateFormat: 'YYYY-MM-DD',
          longDateFormat: 'dddd, D MMMM YYYY',
          timeFormat: 'h(:mm)a',
          showRelativeDates: false,
        }}
      >
        {cells(today, old)}
      </UiSettingsContext.Provider>
    );
    // without relative dates the tooltip names the day, as Sonarr's
    expect(screen.getByText('8:04pm').getAttribute('title')).toBe(
      `Today, ${formatDate(today, 'dddd, D MMMM YYYY')} 8:04pm`
    );
    expect(screen.getByText('2020-02-03').getAttribute('title')).toBe('Monday, 3 February 2020 10:00am');
  });
});
