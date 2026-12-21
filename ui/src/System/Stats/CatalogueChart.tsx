// Catalogue: the bots online and the packets XG knows, a small line chart each.
import { ChartData, ChartOptions, TooltipItem } from 'chart.js';
import React from 'react';
import { Line } from 'react-chartjs-2';
import { StatsSample } from 'Api/types';
import { useUiSettings } from 'Settings/UI/uiSettings';
import './chartSetup';
import ChartContainer from './ChartContainer';
import { baseOptions, timeScale, useGapsPlugin, valueScale } from './chartOptions';
import { Bounds, formatMoment, Point, Sample, series } from './statsData';
import { ChartColors } from './useChartColors';

interface CatalogueChartProps {
  title: string;
  bounds: Bounds;
  samples: Sample[];
  intervalSeconds: number;
  value: (sample: StatsSample) => number;
  gaps: [number, number][];
  colors: ChartColors;
  offKey: { label: string; color: string }[];
}

const compact = new Intl.NumberFormat('en', { notation: 'compact', maximumFractionDigits: 1 });

function CatalogueChart({ title, bounds, samples, intervalSeconds, value, gaps, colors, offKey }: CatalogueChartProps) {
  const formats = useUiSettings();
  const plugins = useGapsPlugin(gaps, colors.off, bounds, formats);

  const data: ChartData<'line', Point[]> = {
    datasets: [
      {
        label: title,
        data: series(samples, intervalSeconds * 1000, value),
        borderColor: colors.accent,
        backgroundColor: colors.accent,
        borderWidth: 1.5,
        pointRadius: 0,
        pointHitRadius: 6,
        spanGaps: false,
      },
    ],
  };

  const options: ChartOptions<'line'> = {
    ...baseOptions,
    interaction: { mode: 'nearest', axis: 'x', intersect: false },
    scales: { x: timeScale(bounds, colors, formats), y: valueScale(colors, (v) => compact.format(v), false) },
    plugins: {
      tooltip: {
        callbacks: {
          title: (items: TooltipItem<'line'>[]) => (items[0] ? formatMoment(bounds, items[0].parsed.x ?? 0, formats) : ''),
          label: (item: TooltipItem<'line'>) => `${title}: ${(item.parsed.y ?? 0).toLocaleString('en')}`,
        },
      },
    },
  };

  return (
    <ChartContainer title={title} description="Catalogue" height={160} keys={offKey}>
      <Line data={data} options={options} plugins={plugins} aria-label={title} role="img" />
    </ChartContainer>
  );
}

export default CatalogueChart;
