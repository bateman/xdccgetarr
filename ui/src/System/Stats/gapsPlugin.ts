// The grey "XG off" bands of the time charts: a rectangle over the whole chart area
// for every gap, drawn before the data. The gaps come through a ref, not the chart's
// options, which chart.js would resolve as indexable options.
import { Plugin } from 'chart.js';
import { MutableRefObject } from 'react';

export interface Gaps {
  ranges: [number, number][];
  color: string;
}

export default function gapsPlugin(gaps: MutableRefObject<Gaps>): Plugin {
  return {
    id: 'xgOffBands',
    beforeDatasetsDraw(chart) {
      const { ranges, color } = gaps.current;
      const x = chart.scales.x;

      if (!x || ranges.length === 0) {
        return;
      }

      const { left, right, top, bottom } = chart.chartArea;
      const context = chart.ctx;

      context.save();
      context.fillStyle = color;

      ranges.forEach(([start, end]) => {
        const from = Math.max(left, x.getPixelForValue(start));
        const to = Math.min(right, x.getPixelForValue(end));

        if (to > from) {
          context.fillRect(from, top, to - from, bottom - top);
        }
      });

      context.restore();
    },
  };
}
