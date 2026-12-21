// Sonarr's date formats (Settings > UI) with Intl and Date instead of moment: the tokens of
// its choices, in English, in the browser's time zone.
const month = new Intl.DateTimeFormat('en', { month: 'short' });
const longMonth = new Intl.DateTimeFormat('en', { month: 'long' });
const weekday = new Intl.DateTimeFormat('en', { weekday: 'long' });
const shortWeekday = new Intl.DateTimeFormat('en', { weekday: 'short' });

const pad = (value: number) => String(value).padStart(2, '0');

const TOKENS: Record<string, (date: Date) => string> = {
  YYYY: (date) => String(date.getFullYear()),
  MMMM: (date) => longMonth.format(date),
  MMM: (date) => month.format(date),
  MM: (date) => pad(date.getMonth() + 1),
  dddd: (date) => weekday.format(date),
  DD: (date) => pad(date.getDate()),
  D: (date) => String(date.getDate()),
  HH: (date) => pad(date.getHours()),
  h: (date) => String(date.getHours() % 12 || 12),
  mm: (date) => pad(date.getMinutes()),
  ss: (date) => pad(date.getSeconds()),
  a: (date) => (date.getHours() < 12 ? 'am' : 'pm'),
};

// the tokens of the formats of Settings › UI only, the longest first: MMMM before MMM and MM
const TOKEN = /YYYY|MMMM|MMM|MM|dddd|DD|D|HH|h|mm|ss|a/g;

// The date in a moment format ("dddd, MMMM D YYYY": "Tuesday, March 25 2014"); other characters stay
export function formatDate(date: Date, format: string) {
  return format.replace(TOKEN, (token) => TOKENS[token](date));
}

export function formatWeekday(date: Date) {
  return weekday.format(date);
}

export function formatShortWeekday(date: Date) {
  return shortWeekday.format(date);
}

// A date of the API, null when there is none or it is no date
export function parseDate(date?: string | number | Date | null) {
  if (date == null || date === '') {
    return null;
  }

  const value = new Date(date);

  return Number.isNaN(value.getTime()) ? null : value;
}

// Calendar days from now to date in local time: 0 today, -1 yesterday, 1 tomorrow
export function daysFrom(now: Date, date: Date) {
  const day = Date.UTC(date.getFullYear(), date.getMonth(), date.getDate());
  const today = Date.UTC(now.getFullYear(), now.getMonth(), now.getDate());

  return Math.round((day - today) / 86400000);
}
