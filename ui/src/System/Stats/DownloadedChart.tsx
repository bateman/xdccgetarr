// Downloaded: the last day as MB/s of every 5-minute sample, a week or month as GB per day.
import { ChartData, ChartOptions, TooltipItem } from 'chart.js';
import React from 'react';
import { Bar, Line } from 'react-chartjs-2';
import { useUiSettings } from 'Settings/UI/uiSettings';
import './chartSetup';
import ChartContainer from './ChartContainer';
import { baseOptions, timeScale, useGapsPlugin, valueScale } from './chartOptions';
import { Bounds, dailyDownloads, formatDay, formatMoment, Point, Sample, speedSeries } from './statsData';
import { ChartColors } from './useChartColors';

interface DownloadedChartProps {
  bounds: Bounds;
  samples: Sample[];
  intervalSeconds: number;
  gaps: [number, number][];
  colors: ChartColors;
  offKey: { label: string; color: string }[];
}

function DownloadedChart({ bounds, samples, intervalSeconds, gaps, colors, offKey }: DownloadedChartProps) {
  const formats = useUiSettings();
  const plugins = useGapsPlugin(gaps, colors.off, bounds, formats);
  const isDay = bounds.range === 'day';

  if (isDay) {
    const data: ChartData<'line', Point[]> = {
      datasets: [
        {
          label: 'MB/s',
          data: speedSeries(samples, intervalSeconds),
          borderColor: colors.accent,
          backgroundColor: colors.accentFill,
          borderWidth: 1.5,
          fill: 'origin',
          pointRadius: 0,
          pointHitRadius: 6,
          spanGaps: false,
        },
      ],
    };

    const options: ChartOptions<'line'> = {
      ...baseOptions,
      interaction: { mode: 'nearest', axis: 'x', intersect: false },
      scales: { x: timeScale(bounds, colors, formats), y: valueScale(colors) },
      plugins: {
        tooltip: {
          callbacks: {
            title: (items: TooltipItem<'line'>[]) => (items[0] ? formatMoment(bounds, items[0].parsed.x ?? 0, formats) : ''),
            label: (item: TooltipItem<'line'>) => `${(item.parsed.y ?? 0).toFixed(2)} MB/s`,
          },
        },
      },
    };

    return (
      <ChartContainer title="Downloaded" description="MB/s, every 5 minutes" keys={offKey}>
        <Line data={data} options={options} plugins={plugins} aria-label="Download speed" role="img" />
      </ChartContainer>
    );
  }

  const data: ChartData<'bar', Point[]> = {
    datasets: [
      {
        label: 'GB',
        data: dailyDownloads(samples, bounds.axisMin, bounds.axisMax),
        backgroundColor: colors.accent,
        hoverBackgroundColor: colors.accent,
        borderRadius: 3,
        barPercentage: 0.8,
        categoryPercentage: 1,
      },
    ],
  };

  const options: ChartOptions<'bar'> = {
    ...baseOptions,
    scales: { x: timeScale(bounds, colors, formats), y: valueScale(colors) },
    plugins: {
      tooltip: {
        callbacks: {
          title: (items: TooltipItem<'bar'>[]) => (items[0] ? formatDay(items[0].parsed.x ?? 0, formats) : ''),
          label: (item: TooltipItem<'bar'>) => `${(item.parsed.y ?? 0).toFixed(2)} GB`,
        },
      },
    },
  };

  return (
    <ChartContainer title="Downloaded" description="GB per day" keys={offKey}>
      <Bar data={data} options={options} plugins={plugins} aria-label="Downloaded per day" role="img" />
    </ChartContainer>
  );
}

export default DownloadedChart;
