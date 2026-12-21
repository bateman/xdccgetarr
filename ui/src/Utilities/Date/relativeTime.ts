import { formatDate, parseDate } from './dateParts';

// moment's relative times, which Sonarr's System › Tasks shows (moment().fromNow() and
// moment.duration().humanize(), English, its default thresholds), without moment.
// XG's tasks can run every few seconds: humanizeDuration gives "5 seconds" there, where
// moment says "a few seconds".
const SECOND = 1000;
const MINUTE = 60 * SECOND;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;
// moment's month and year, from its 400-year cycle of 146097 days
const MONTH = (DAY * 146097) / 4800;
const YEAR = MONTH * 12;

const plural = (count: number, unit: string, single: string) =>
  count <= 1 ? single : `${count} ${unit}s`;

// "a few seconds", "a minute", "5 minutes", "an hour", "3 days", ...
function relative(milliseconds: number) {
  const abs = Math.abs(milliseconds);
  const seconds = Math.round(abs / SECOND);
  const minutes = Math.round(abs / MINUTE);
  const hours = Math.round(abs / HOUR);
  const days = Math.round(abs / DAY);
  const months = Math.round(abs / MONTH);
  const years = Math.round(abs / YEAR);

  if (seconds < 45) return 'a few seconds';
  if (minutes < 45) return plural(minutes, 'minute', 'a minute');
  if (hours < 22) return plural(hours, 'hour', 'an hour');
  if (days < 26) return plural(days, 'day', 'a day');
  if (months < 11) return plural(months, 'month', 'a month');

  return plural(years, 'year', 'a year');
}

// as moment(date).fromNow(): "5 minutes ago", "in an hour"
export function fromNow(date?: string | null, now = Date.now()) {
  if (!date) {
    return '';
  }

  const time = new Date(date).getTime();

  if (Number.isNaN(time)) {
    return '';
  }

  const text = relative(time - now);

  return time > now ? `in ${text}` : `${text} ago`;
}

// as Sonarr's interval: moment.duration(minutes, 'minutes').humanize() with "a"/"an"
// as 1 ("1 hour", "20 minutes", "7 days"); under a minute in seconds
export function humanizeDuration(minutes: number) {
  const milliseconds = minutes * MINUTE;

  if (milliseconds < 45 * SECOND) {
    const seconds = Math.max(1, Math.round(milliseconds / SECOND));

    return seconds === 1 ? '1 second' : `${seconds} seconds`;
  }

  return relative(milliseconds).replace(/^an?(?=\s)/, '1');
}

// a task's date as Sonarr's System › Tasks shows it: relative with Show Relative Dates,
// else in the Short Date Format; "-" without one
export function formatTaskDate(
  date: string | null | undefined,
  showRelativeDates: boolean,
  shortDateFormat: string,
  now = Date.now()
) {
  const parsed = parseDate(date);

  if (!parsed) {
    return '-';
  }

  return showRelativeDates ? fromNow(date, now) : formatDate(parsed, shortDateFormat);
}
