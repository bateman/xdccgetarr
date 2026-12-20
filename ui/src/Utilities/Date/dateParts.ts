// The pieces of Sonarr's default date and time formats (Settings > UI: short date
// "MMM D YYYY", long date "dddd, MMMM D YYYY"), with Intl and Date instead of
// moment, and the time on 24 hours ("14:32").
const month = new Intl.DateTimeFormat('en', { month: 'short' });
const longMonth = new Intl.DateTimeFormat('en', { month: 'long' });
const weekday = new Intl.DateTimeFormat('en', { weekday: 'long' });

const pad = (value: number) => String(value).padStart(2, '0');

export function formatTime(date: Date, includeSeconds = false) {
  const time = `${pad(date.getHours())}:${pad(date.getMinutes())}`;

  return includeSeconds ? `${time}:${pad(date.getSeconds())}` : time;
}

export function formatShortDate(date: Date) {
  return `${month.format(date)} ${date.getDate()} ${date.getFullYear()}`;
}

export function formatLongDate(date: Date) {
  return `${weekday.format(date)}, ${longMonth.format(date)} ${date.getDate()} ${date.getFullYear()}`;
}

export function formatWeekday(date: Date) {
  return weekday.format(date);
}

// Calendar days from now to date in local time: 0 today, -1 yesterday, 1 tomorrow
export function daysFrom(now: Date, date: Date) {
  const day = Date.UTC(date.getFullYear(), date.getMonth(), date.getDate());
  const today = Date.UTC(now.getFullYear(), now.getMonth(), now.getDate());

  return Math.round((day - today) / 86400000);
}
