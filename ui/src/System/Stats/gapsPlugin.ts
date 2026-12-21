// The "XG off" bands of the time charts: a hatched rectangle over the whole chart area for
// every gap, drawn before the data, light enough to read as a state rather than an error.
// Over a band the canvas title gives its start and end. The gaps come through a ref, not the
// chart's options, which chart.js would resolve as indexable options.
import { Chart, Plugin } from 'chart.js';
import { MutableRefObject } from 'react';

export type Range = [number, number];

export interface Gaps {
  ranges: Range[];
  color: string;
  label: (range: Range) => string;
}

export function gapAt(ranges: Range[], value: number): Range | undefined {
  return ranges.find(([start, end]) => value >= start && value <= end);
}

const TILE = 8;

// thin diagonal lines in the colour, repeated
function hatch(chart: Chart, color: string): CanvasPattern | string {
  const tile = document.createElement('canvas');
  tile.width = TILE;
  tile.height = TILE;
  const context = tile.getContext('2d');

  if (!context) {
    return color;
  }

  context.strokeStyle = color;
  context.lineWidth = 1;
  context.beginPath();
  // the main diagonal and its two halves at the corners, so the tiles join
  [
    [0, TILE, TILE, 0],
    [-TILE / 2, TILE / 2, TILE / 2, -TILE / 2],
    [TILE / 2, TILE * 1.5, TILE * 1.5, TILE / 2],
  ].forEach(([x1, y1, x2, y2]) => {
    context.moveTo(x1, y1);
    context.lineTo(x2, y2);
  });
  context.stroke();

  return chart.ctx.createPattern(tile, 'repeat') ?? color;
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
      context.fillStyle = hatch(chart, color);

      ranges.forEach(([start, end]) => {
        const from = Math.max(left, x.getPixelForValue(start));
        const to = Math.min(right, x.getPixelForValue(end));

        if (to > from) {
          context.fillRect(from, top, to - from, bottom - top);
        }
      });

      context.restore();
    },
    afterEvent(chart, args) {
      const { ranges, label } = gaps.current;
      const x = chart.scales.x;
      const { event, inChartArea } = args;
      const range =
        x && inChartArea && event.type === 'mousemove' && event.x !== null
          ? gapAt(ranges, x.getValueForPixel(event.x) ?? NaN)
          : undefined;
      const title = range ? label(range) : '';

      if (chart.canvas.title !== title) {
        chart.canvas.title = title;
      }
    },
  };
}
