// Sonarr's date formats (Settings > UI) with Intl and Date instead of moment: the tokens of
// its choices, in English, in the time zone of Settings › UI (the browser's when none).

// The zone every date is shown in, '' for the browser's: UiSettingsProvider sets it, as
// Sonarr's Page sets moment.tz.setDefault
let currentZone = '';

const zoneFormats = new Map<string, Intl.DateTimeFormat>();

function zoneFormat(zone: string) {
  let format = zoneFormats.get(zone);

  if (!format) {
    format = new Intl.DateTimeFormat('en-US', {
      timeZone: zone,
      hourCycle: 'h23',
      year: 'numeric',
      month: 'numeric',
      day: 'numeric',
      hour: 'numeric',
      minute: 'numeric',
      second: 'numeric',
    });
    zoneFormats.set(zone, format);
  }

  return format;
}

// A zone this browser does not know is the browser's own, as in Sonarr
export function setTimeZone(zone: string) {
  try {
    if (zone) {
      zoneFormat(zone);
    }
    currentZone = zone;
  } catch (error) {
    console.error(`Error converting to timezone ${zone}. Using system timezone.`, error);
    currentZone = '';
  }
}

export function getTimeZone() {
  return currentZone;
}

export interface DateParts {
  year: number;
  // 1 to 12
  month: number;
  day: number;
  hour: number;
  minute: number;
  second: number;
  // 0 Sunday to 6 Saturday
  weekday: number;
}

// The wall clock of date in zone
export function partsOf(date: Date | number, zone = currentZone): DateParts {
  const value = new Date(date);

  if (!zone) {
    return {
      year: value.getFullYear(),
      month: value.getMonth() + 1,
      day: value.getDate(),
      hour: value.getHours(),
      minute: value.getMinutes(),
      second: value.getSeconds(),
      weekday: value.getDay(),
    };
  }

  const parts: Record<string, number> = {};

  zoneFormat(zone)
    .formatToParts(value)
    .forEach(({ type, value: part }) => {
      parts[type] = Number(part);
    });

  return {
    year: parts.year,
    month: parts.month,
    day: parts.day,
    hour: parts.hour % 24,
    minute: parts.minute,
    second: parts.second,
    weekday: new Date(Date.UTC(parts.year, parts.month - 1, parts.day)).getUTCDay(),
  };
}

// the zone's offset at time: its wall clock read as UTC, minus time (to the second)
function offsetAt(time: number, zone: string) {
  const p = partsOf(time, zone);

  return Date.UTC(p.year, p.month - 1, p.day, p.hour, p.minute, p.second) - Math.floor(time / 1000) * 1000;
}

const DAY = 24 * 60 * 60 * 1000;

// The instant of a wall-clock time in zone. As Date does in the browser's: in the overlap of
// a DST change the earlier one, in its gap the time moved on by the gap (02:30 is 03:30)
export function zonedTime(year: number, month: number, day: number, hour = 0, zone = currentZone) {
  if (!zone) {
    return new Date(year, month - 1, day, hour).getTime();
  }

  const wall = Date.UTC(year, month - 1, day, hour);
  // with the offsets of a day before and after: two DST changes are never that close
  const candidates = [wall - offsetAt(wall - DAY, zone), wall - offsetAt(wall + DAY, zone)];
  const matching = candidates.filter((time) => time + offsetAt(time, zone) === wall);

  return matching.length > 0 ? Math.min(...matching) : Math.max(...candidates);
}

// The midnight of time's day in zone, or of the day days later; a day can be 23 or 25 hours
export function startOfDay(time: number, days = 0, zone = currentZone) {
  const p = partsOf(time, zone);
  const day = new Date(Date.UTC(p.year, p.month - 1, p.day + days));

  return zonedTime(day.getUTCFullYear(), day.getUTCMonth() + 1, day.getUTCDate(), 0, zone);
}

// English names, whatever the zone
const names = (options: Intl.DateTimeFormatOptions, count: number, date: (i: number) => number) => {
  const format = new Intl.DateTimeFormat('en', { ...options, timeZone: 'UTC' });

  return Array.from({ length: count }, (_, i) => format.format(date(i)));
};

const monthOf = (i: number) => Date.UTC(2000, i, 1);
// 2 January 2000 was a Sunday
const weekdayOf = (i: number) => Date.UTC(2000, 0, 2 + i);

const SHORT_MONTHS = names({ month: 'short' }, 12, monthOf);
const LONG_MONTHS = names({ month: 'long' }, 12, monthOf);
const WEEKDAYS = names({ weekday: 'long' }, 7, weekdayOf);
const SHORT_WEEKDAYS = names({ weekday: 'short' }, 7, weekdayOf);

const pad = (value: number) => String(value).padStart(2, '0');

const TOKENS: Record<string, (date: DateParts) => string> = {
  YYYY: (date) => String(date.year),
  MMMM: (date) => LONG_MONTHS[date.month - 1],
  MMM: (date) => SHORT_MONTHS[date.month - 1],
  MM: (date) => pad(date.month),
  dddd: (date) => WEEKDAYS[date.weekday],
  DD: (date) => pad(date.day),
  D: (date) => String(date.day),
  HH: (date) => pad(date.hour),
  h: (date) => String(date.hour % 12 || 12),
  mm: (date) => pad(date.minute),
  ss: (date) => pad(date.second),
  a: (date) => (date.hour < 12 ? 'am' : 'pm'),
};

// the tokens of the formats of Settings › UI only, the longest first: MMMM before MMM and MM
const TOKEN = /YYYY|MMMM|MMM|MM|dddd|DD|D|HH|h|mm|ss|a/g;

// The date in a moment format ("dddd, MMMM D YYYY": "Tuesday, March 25 2014"); other characters stay
export function formatDate(date: Date | number, format: string, zone = currentZone) {
  const parts = partsOf(date, zone);

  return format.replace(TOKEN, (token) => TOKENS[token](parts));
}

export function formatWeekday(date: Date | number) {
  return WEEKDAYS[partsOf(date).weekday];
}

export function formatShortWeekday(date: Date | number) {
  return SHORT_WEEKDAYS[partsOf(date).weekday];
}

// A date of the API, null when there is none or it is no date
export function parseDate(date?: string | number | Date | null) {
  if (date == null || date === '') {
    return null;
  }

  const value = new Date(date);

  return Number.isNaN(value.getTime()) ? null : value;
}

// Calendar days from now to date in the zone: 0 today, -1 yesterday, 1 tomorrow
export function daysFrom(now: Date, date: Date) {
  const day = partsOf(date);
  const today = partsOf(now);

  return Math.round(
    (Date.UTC(day.year, day.month - 1, day.day) - Date.UTC(today.year, today.month - 1, today.day)) / 86400000
  );
}
