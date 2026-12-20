import { render, screen } from '@testing-library/react';
import React from 'react';
import { describe, expect, it } from 'vitest';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';
import getRelativeDate from 'Utilities/Date/getRelativeDate';

// local times, so the test holds in every time zone; "now" is Sunday, December 20 2026
const now = new Date(2026, 11, 20, 15, 0);
const at = (day: number, hours: number, minutes: number) => new Date(2026, 11, day, hours, minutes).toISOString();

describe('getRelativeDate', () => {
  it('shows the time for today, Yesterday, a weekday within a week, else the date', () => {
    expect(getRelativeDate(at(20, 14, 32), now)).toBe('14:32');
    expect(getRelativeDate(at(20, 0, 5), now)).toBe('00:05');
    expect(getRelativeDate(at(19, 23, 59), now)).toBe('Yesterday');
    expect(getRelativeDate(at(21, 9, 0), now)).toBe('Tomorrow');
    expect(getRelativeDate(at(15, 8, 0), now)).toBe('Tuesday');
    expect(getRelativeDate(at(14, 8, 0), now)).toBe('Monday');
    expect(getRelativeDate(at(13, 8, 0), now)).toBe('Dec 13 2026');
    expect(getRelativeDate(new Date(2025, 0, 3, 8, 0).toISOString(), now)).toBe('Jan 3 2025');
  });

  it('shows nothing for a date that never happened', () => {
    expect(getRelativeDate(null, now)).toBe('');
    expect(getRelativeDate('not a date', now)).toBe('');
  });
});

describe('formatDateTime', () => {
  it('writes the whole date and the time, as Sonarr by default', () => {
    expect(formatDateTime(at(19, 9, 7))).toBe('Saturday, December 19 2026 09:07');
    expect(formatDateTime(at(19, 9, 7), { includeSeconds: true })).toBe('Saturday, December 19 2026 09:07:00');
    expect(formatDateTime(undefined)).toBe('');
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
  it('shows the relative date with the whole one as its tooltip', () => {
    const today = new Date();
    today.setHours(8, 4, 0, 0);
    render(
      <table>
        <tbody>
          <tr>
            <RelativeDateCell date={today.toISOString()} data-label="Date" />
            <RelativeDateCell date={null} data-label="Last seen" />
          </tr>
        </tbody>
      </table>
    );
    const cell = screen.getByText('08:04');
    expect(cell.getAttribute('data-label')).toBe('Date');
    expect(cell.getAttribute('title')).toBe(formatDateTime(today.toISOString()));
    // no date: an empty cell, which a phone card leaves out
    expect(document.querySelector('td[data-label="Last seen"]')?.textContent).toBe('');
  });
});
