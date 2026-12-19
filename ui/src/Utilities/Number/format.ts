// Sizes, speeds and durations as the *arr apps show them
const UNITS = ['B', 'KB', 'MB', 'GB', 'TB'];

export function formatBytes(bytes: number | undefined | null) {
  if (bytes == null || !Number.isFinite(bytes) || bytes < 0) {
    return '';
  }

  let value = bytes;
  let unit = 0;

  while (value >= 1024 && unit < UNITS.length - 1) {
    value /= 1024;
    unit++;
  }

  return `${unit === 0 ? value : value.toFixed(1)} ${UNITS[unit]}`;
}

export function formatSpeed(bytesPerSecond: number | undefined | null) {
  return bytesPerSecond ? `${formatBytes(bytesPerSecond)}/s` : '';
}

export function formatDuration(seconds: number | undefined | null) {
  if (seconds == null || !Number.isFinite(seconds) || seconds <= 0) {
    return '';
  }

  const h = Math.floor(seconds / 3600);
  const m = Math.floor((seconds % 3600) / 60);
  const s = Math.floor(seconds % 60);

  return h > 0 ? `${h}h ${m}m` : m > 0 ? `${m}m ${s}s` : `${s}s`;
}

export function percent(part: number, whole: number) {
  return whole > 0 ? Math.min(100, (part / whole) * 100) : 0;
}

// A date of the API in local time; '' for one that never happened
export function formatTime(iso: string | undefined | null) {
  return iso ? new Date(iso).toLocaleString() : '';
}
