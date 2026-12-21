// Based on Sonarr's Utilities/Date/formatDateTime.ts (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-21: Date instead of moment.
import translate from 'Utilities/String/translate';
import { daysFrom, formatDate, parseDate } from './dateParts';
import formatTime from './formatTime';

function getRelativeDay(date: Date, now: Date) {
  switch (daysFrom(now, date)) {
    case -1:
      return translate('Yesterday');
    case 0:
      return translate('Today');
    case 1:
      return translate('Tomorrow');
    default:
      return '';
  }
}

// The date in dateFormat and the time in timeFormat ("Saturday, December 19 2026 14:32"),
// with Today, Yesterday or Tomorrow before them when includeRelativeDay
function formatDateTime(
  date: string | number | Date | null | undefined,
  dateFormat: string,
  timeFormat: string,
  { includeSeconds = false, includeRelativeDay = false, now = new Date() } = {}
) {
  const dateTime = parseDate(date);

  if (!dateTime) {
    return '';
  }

  const relativeDay = includeRelativeDay ? getRelativeDay(dateTime, now) : '';
  const formattedDate = formatDate(dateTime, dateFormat);
  const formattedTime = formatTime(dateTime, timeFormat, {
    includeMinuteZero: true,
    includeSeconds,
  });

  if (relativeDay) {
    return translate('FormatDateTimeRelative', {
      relativeDay,
      formattedDate,
      formattedTime,
    });
  }

  return translate('FormatDateTime', { formattedDate, formattedTime });
}

export default formatDateTime;
