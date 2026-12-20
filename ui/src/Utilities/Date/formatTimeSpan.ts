// Based on Sonarr's Utilities/Date/formatTimeSpan.ts (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-20: seconds instead of a .NET TimeSpan string,
// no moment ("1d 02:03:00", or "00:06:40" under a day).
const pad = (value: number) => String(value).padStart(2, '0');

function formatTimeSpan(seconds?: number | null) {
  if (!seconds || !Number.isFinite(seconds) || seconds < 0) {
    return '';
  }

  const total = Math.floor(seconds);
  const days = Math.floor(total / 86400);
  const time = `${pad(Math.floor((total % 86400) / 3600))}:${pad(Math.floor((total % 3600) / 60))}:${pad(total % 60)}`;

  return days > 0 ? `${days}d ${time}` : time;
}

export default formatTimeSpan;
