// Speeds and percentages (sizes: formatBytes, as Sonarr's; durations: Utilities/Date/formatTimeSpan)
import formatBytes from './formatBytes';

// always one decimal ("326.0 KiB/s"): the text keeps its length while the speed changes
export function formatSpeed(bytesPerSecond: number | undefined | null) {
  return bytesPerSecond ? `${formatBytes(bytesPerSecond, true)}/s` : '';
}

export function percent(part: number, whole: number) {
  return whole > 0 ? Math.min(100, (part / whole) * 100) : 0;
}
