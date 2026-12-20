// Based on Sonarr's Utilities/Date/formatDateTime.ts (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-20: Date instead of moment, Sonarr's default
// long date and a 24-hour time ("Saturday, December 19 2026 14:32").
import { formatLongDate, formatTime } from './dateParts';

function formatDateTime(date?: string | null, { includeSeconds = false } = {}) {
  if (!date) {
    return '';
  }

  const value = new Date(date);

  if (Number.isNaN(value.getTime())) {
    return '';
  }

  return `${formatLongDate(value)} ${formatTime(value, includeSeconds)}`;
}

export default formatDateTime;
