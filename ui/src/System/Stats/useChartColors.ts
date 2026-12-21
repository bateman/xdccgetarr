// The colours of the charts, from the theme's CSS variables: a canvas has no CSS, so
// they are read from the page and drawn again when the theme changes (UiSettingsProvider
// sets data-theme and data-color-impaired on <html>, Settings › UI and the system).
import { useMemo, useSyncExternalStore } from 'react';

function subscribe(onChange: () => void) {
  const observer = new MutationObserver(onChange);

  observer.observe(document.documentElement, {
    attributes: true,
    attributeFilter: ['data-theme', 'data-color-impaired'],
  });

  return () => observer.disconnect();
}

function themeKey() {
  const root = document.documentElement;

  return `${root.getAttribute('data-theme')}|${root.getAttribute('data-color-impaired')}`;
}

let probe: HTMLCanvasElement | null = null;

// The theme's colours are oklch: chart.js can not mix those (for its hover colours),
// so they become rgba through a canvas pixel
function toRgba(color: string, alpha: number) {
  try {
    probe ??= document.createElement('canvas');
    probe.width = 1;
    probe.height = 1;
    const context = probe.getContext('2d', { willReadFrequently: true });

    if (!context) {
      return null;
    }

    context.clearRect(0, 0, 1, 1);
    context.fillStyle = '#000';
    context.fillStyle = color;
    context.fillRect(0, 0, 1, 1);
    const [r, g, b] = context.getImageData(0, 0, 1, 1).data;

    return `rgba(${r}, ${g}, ${b}, ${alpha})`;
  } catch {
    return null;
  }
}

// A variable of the theme as a colour chart.js can draw, the fallback without the theme (tests)
export function readThemeColor(variable: string, fallback: string, alpha = 1) {
  const value = getComputedStyle(document.documentElement).getPropertyValue(variable).trim();

  if (!value) {
    return fallback;
  }

  return toRgba(value, alpha) ?? value;
}

export interface ChartColors {
  accent: string;
  accentFill: string;
  connected: string;
  down: string;
  off: string;
  text: string;
  grid: string;
}

export default function useChartColors(): ChartColors {
  const theme = useSyncExternalStore(subscribe, themeKey);

  return useMemo(
    () => ({
      // the acid lime of the theme
      accent: readThemeColor('--accent', 'rgb(160, 210, 40)'),
      accentFill: readThemeColor('--accent', 'rgba(160, 210, 40, 0.25)', 0.25),
      connected: readThemeColor('--successColor', 'rgb(70, 160, 100)'),
      down: readThemeColor('--dangerColor', 'rgb(200, 80, 60)'),
      // XG off: the lines of the hatched bands behind the data
      off: readThemeColor('--inkFaint', 'rgba(128, 128, 128, 0.35)', 0.35),
      text: readThemeColor('--inkMuted', 'rgb(110, 110, 120)'),
      grid: readThemeColor('--hairline', 'rgba(128, 128, 128, 0.3)'),
    }),
    // the theme changes what the variables hold
    [theme]
  );
}
