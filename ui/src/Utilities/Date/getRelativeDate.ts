// Based on Sonarr's Utilities/Date/getRelativeDate.ts (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-21: Date and Intl instead of moment.
import translate from 'Utilities/String/translate';
import { daysFrom, formatDate, formatWeekday, parseDate } from './dateParts';
import formatDateTime from './formatDateTime';
import formatTime from './formatTime';

interface GetRelativeDateOptions {
  date?: string | null;
  shortDateFormat: string;
  showRelativeDates: boolean;
  timeFormat?: string;
  includeSeconds?: boolean;
  timeForToday?: boolean;
  includeTime?: boolean;
  now?: Date;
}

function getRelativeDate({
  date,
  shortDateFormat,
  showRelativeDates,
  timeFormat,
  includeSeconds = false,
  timeForToday = false,
  includeTime = false,
  now = new Date(),
}: GetRelativeDateOptions) {
  const value = parseDate(date);

  if (!value) {
    return '';
  }

  if ((includeTime || timeForToday) && !timeFormat) {
    throw new Error(
      "getRelativeDate: 'timeFormat' is required when 'includeTime' or 'timeForToday' is true"
    );
  }

  const days = daysFrom(now, value);
  const time = timeFormat
    ? formatTime(value, timeFormat, {
        includeMinuteZero: true,
        includeSeconds,
      })
    : '';

  if (days === 0 && timeForToday) {
    return time;
  }

  if (!showRelativeDates) {
    return formatDate(value, shortDateFormat);
  }

  if (days === -1) {
    return includeTime ? translate('YesterdayAt', { time }) : translate('Yesterday');
  }

  if (days === 0) {
    return includeTime ? translate('TodayAt', { time }) : translate('Today');
  }

  if (days === 1) {
    return includeTime ? translate('TomorrowAt', { time }) : translate('Tomorrow');
  }

  // Sonarr's isInNextWeek: after now, up to the end of the sixth day from today; a date
  // of the past week shows as a date
  if (days > 0 && days < 7) {
    const day = formatWeekday(value);

    return includeTime ? translate('DayOfWeekAt', { day, time }) : day;
  }

  return includeTime && timeFormat
    ? formatDateTime(value, shortDateFormat, timeFormat, { includeSeconds })
    : formatDate(value, shortDateFormat);
}

export default getRelativeDate;
