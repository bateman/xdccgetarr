// Networks: a row per network, green while connected, red while down, nothing while
// disabled; floating bars of [start, end] on the time axis.
import { ChartData, ChartOptions, Scale, TooltipItem } from 'chart.js';
import React from 'react';
import { Bar } from 'react-chartjs-2';
import { useUiSettings } from 'Settings/UI/uiSettings';
import './chartSetup';
import ChartContainer from './ChartContainer';
import { baseOptions, timeScale, useGapsPlugin } from './chartOptions';
import { Bounds, formatMoment, NetworkRow, NetworkSegment } from './statsData';
import { ChartColors } from './useChartColors';

interface NetworksChartProps {
  bounds: Bounds;
  rows: NetworkRow[];
  segments: NetworkSegment[];
  gaps: [number, number][];
  colors: ChartColors;
}

type Span = { x: [number, number]; y: string };

const MAX_LABEL = 16;

function NetworksChart({ bounds, rows, segments, gaps, colors }: NetworksChartProps) {
  const formats = useUiSettings();
  const plugins = useGapsPlugin(gaps, colors.off, bounds, formats);
  const of = (connected: boolean) =>
    segments.filter((s) => s.connected === connected).map((s): Span => ({ x: [s.start, s.end], y: s.label }));
  const dataset = { grouped: false, barPercentage: 0.7, categoryPercentage: 1, borderSkipped: false };

  const data: ChartData<'bar', Span[]> = {
    labels: rows.map((row) => row.label),
    datasets: [
      { ...dataset, label: 'Connected', data: of(true), backgroundColor: colors.connected, hoverBackgroundColor: colors.connected },
      { ...dataset, label: 'Down', data: of(false), backgroundColor: colors.down, hoverBackgroundColor: colors.down },
    ],
  };

  const options: ChartOptions<'bar'> = {
    ...baseOptions,
    indexAxis: 'y',
    scales: {
      x: timeScale(bounds, colors, formats),
      y: {
        type: 'category',
        grid: { display: false },
        border: { color: colors.grid },
        ticks: {
          color: colors.text,
          // a long name would leave a phone no room for the bars
          callback(this: Scale, value: number | string) {
            const label = this.getLabelForValue(Number(value));

            return label.length > MAX_LABEL ? `${label.slice(0, MAX_LABEL - 1)}…` : label;
          },
        },
      },
    },
    plugins: {
      tooltip: {
        callbacks: {
          title: (items: TooltipItem<'bar'>[]) => (items[0] ? String(items[0].label) : ''),
          label: (item: TooltipItem<'bar'>) => {
            const [start, end] = (item.raw as Span).x;

            return `${item.dataset.label}: ${formatMoment(bounds, start, formats)} – ${formatMoment(bounds, end, formats)}`;
          },
        },
      },
    },
  };

  return (
    <ChartContainer
      title="Networks"
      description="Enabled networks; none while disabled"
      height={Math.max(90, rows.length * 34 + 40)}
      keys={[
        { label: 'Connected', color: colors.connected },
        { label: 'Down', color: colors.down },
        // no XG off without a band, as before the first sample
        ...(gaps.length > 0 ? [{ label: 'XG off', color: colors.off, hatched: true }] : []),
      ]}
    >
      {rows.length > 0 ? (
        <Bar data={data} options={options} plugins={plugins} aria-label="Networks connected over time" role="img" />
      ) : (
        <p>No network was enabled in this range.</p>
      )}
    </ChartContainer>
  );
}

export default NetworksChart;
