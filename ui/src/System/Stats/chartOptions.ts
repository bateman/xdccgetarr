// What the Stats page's charts share: a time axis in milliseconds with the page's
// ticks, a value axis from 0, the theme's colours, no animation, and the XG off bands.
import { Plugin, Scale } from 'chart.js';
import { useMemo, useRef } from 'react';
import gapsPlugin, { Gaps, Range } from './gapsPlugin';
import { DEFAULT_DATE_FORMATS, DateFormats } from 'Utilities/Date/dateFormats';
import { Bounds, formatMoment, formatTick, timeTicks } from './statsData';
import { ChartColors } from './useChartColors';

export function timeScale(bounds: Bounds, colors: ChartColors, formats: DateFormats = DEFAULT_DATE_FORMATS) {
  const ticks = timeTicks(bounds);

  return {
    type: 'linear' as const,
    min: bounds.axisMin,
    max: bounds.axisMax,
    grid: { display: false },
    border: { color: colors.grid },
    ticks: {
      color: colors.text,
      autoSkip: true,
      maxRotation: 0,
      callback: (value: number | string) => formatTick(bounds, Number(value), formats),
    },
    afterBuildTicks: (scale: Scale) => {
      scale.ticks = ticks.map((value) => ({ value }));
    },
  };
}

// from 0, or around the values (a count that hardly changes would be a flat line at the top)
export function valueScale(colors: ChartColors, format?: (value: number) => string, fromZero = true) {
  return {
    type: 'linear' as const,
    beginAtZero: fromZero,
    grace: fromZero ? 0 : '10%',
    grid: { color: colors.grid },
    border: { display: false },
    ticks: {
      color: colors.text,
      maxTicksLimit: 5,
      ...(format ? { callback: (value: number | string) => format(Number(value)) } : {}),
    },
  };
}

export const baseOptions = {
  responsive: true,
  maintainAspectRatio: false,
  animation: false as const,
};

export function gapLabel(bounds: Bounds, [start, end]: Range, formats: DateFormats = DEFAULT_DATE_FORMATS) {
  return `XG off: ${formatMoment(bounds, start, formats)} – ${formatMoment(bounds, end, formats)}`;
}

// The plugin of one chart, drawing the gaps of its latest render
export function useGapsPlugin(
  ranges: Range[],
  color: string,
  bounds: Bounds,
  formats: DateFormats = DEFAULT_DATE_FORMATS
): Plugin[] {
  const label = (range: Range) => gapLabel(bounds, range, formats);
  const gaps = useRef<Gaps>({ ranges, color, label });
  gaps.current = { ranges, color, label };

  return useMemo(() => [gapsPlugin(gaps)], []);
}
