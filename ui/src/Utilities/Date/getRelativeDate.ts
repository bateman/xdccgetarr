// Based on Sonarr's Utilities/Date/getRelativeDate.ts (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-20: Date and Intl instead of moment, Sonarr's
// default formats with relative dates on and the time for today; a weekday for the
// past week too (XG's dates are in the past), not only for the next one.
import { daysFrom, formatShortDate, formatTime, formatWeekday } from './dateParts';

function getRelativeDate(date?: string | null, now = new Date()) {
  if (!date) {
    return '';
  }

  const value = new Date(date);

  if (Number.isNaN(value.getTime())) {
    return '';
  }

  const days = daysFrom(now, value);

  if (days === 0) {
    return formatTime(value);
  }

  if (days === -1) {
    return 'Yesterday';
  }

  if (days === 1) {
    return 'Tomorrow';
  }

  if (Math.abs(days) < 7) {
    return formatWeekday(value);
  }

  return formatShortDate(value);
}

export default getRelativeDate;
