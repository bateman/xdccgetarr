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

// thin diagonal lines in the colour, repeated; the tile in device pixels, as the chart's
// context is scaled by the pixel ratio and would blur a tile of CSS pixels
function hatch(chart: Chart, color: string): CanvasPattern | string {
  const ratio = chart.currentDevicePixelRatio || 1;
  const tile = document.createElement('canvas');
  tile.width = Math.round(TILE * ratio);
  tile.height = Math.round(TILE * ratio);
  const context = tile.getContext('2d');

  if (!context) {
    return color;
  }

  context.scale(ratio, ratio);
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

  const pattern = chart.ctx.createPattern(tile, 'repeat');

  if (!pattern) {
    return color;
  }

  pattern.setTransform(new DOMMatrix().scale(1 / ratio));

  return pattern;
}

export default function gapsPlugin(gaps: MutableRefObject<Gaps>): Plugin {
  // a hover redraws the chart: the pattern is made again only for another colour or ratio
  let cached: { key: string; fill: CanvasPattern | string } | undefined;
  const fillFor = (chart: Chart, color: string) => {
    const key = `${color} ${chart.currentDevicePixelRatio}`;

    if (cached?.key !== key) {
      cached = { key, fill: hatch(chart, color) };
    }

    return cached.fill;
  };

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
      context.fillStyle = fillFor(chart, color);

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
