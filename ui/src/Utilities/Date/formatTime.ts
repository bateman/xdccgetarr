// Based on Sonarr's Utilities/Date/formatTime.ts (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-21: Date instead of moment (dateParts' formatDate),
// in the time zone of Settings › UI.
import { formatDate, parseDate, partsOf } from './dateParts';

// The time in Sonarr's time format: "h(:mm)a" leaves out :00 ("5pm", "5:30pm") unless
// includeMinuteZero, and gets the seconds with includeSeconds ("5:30:12pm", "17:30:12")
function formatTime(
  date: string | number | Date | null | undefined,
  timeFormat: string,
  { includeMinuteZero = false, includeSeconds = false } = {}
) {
  const time = parseDate(date);

  if (!time) {
    return '';
  }

  let format = timeFormat;

  if (includeSeconds) {
    format = format.replace(/\(?:mm\)?/, ':mm:ss');
  } else if (includeMinuteZero || partsOf(time).minute !== 0) {
    format = format.replace('(:mm)', ':mm');
  } else {
    format = format.replace('(:mm)', '');
  }

  return formatDate(time, format);
}

export default formatTime;
