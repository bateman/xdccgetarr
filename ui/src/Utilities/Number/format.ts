// Sizes and speeds as the *arr apps show them (durations: Utilities/Date/formatTimeSpan)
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

export function percent(part: number, whole: number) {
  return whole > 0 ? Math.min(100, (part / whole) * 100) : 0;
}
