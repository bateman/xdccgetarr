// System › Stats: what XG downloaded, its networks and its catalogue over the last
// day, week or month, from the samples it takes every 5 minutes while it runs.
import React from 'react';
import { useSearchParams } from 'react-router-dom';
import { useStats } from 'Api/hooks';
import Alert from 'Components/Alert';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import { icons, kinds } from 'Helpers/Props';
import CatalogueChart from './Stats/CatalogueChart';
import DownloadedChart from './Stats/DownloadedChart';
import NetworksChart from './Stats/NetworksChart';
import {
  findGaps,
  firstSampleOf,
  formatDecimalBytes,
  isStatsRange,
  networkSegments,
  RANGES,
  samplesOf,
  StatsRange,
  summarize,
} from './Stats/statsData';
import useChartColors from './Stats/useChartColors';
import styles from './StatsPage.module.css';

function RangeSelector({ range, onChange }: { range: StatsRange; onChange: (range: StatsRange) => void }) {
  return (
    <div className={styles.ranges} role="group" aria-label="Range">
      {RANGES.map(({ key, label }) => (
        <button
          key={key}
          type="button"
          className={styles.range}
          aria-pressed={key === range}
          onClick={() => onChange(key)}
        >
          {label}
        </button>
      ))}
    </div>
  );
}

function Tile({ label, value }: { label: string; value: string }) {
  return (
    <div className={styles.tile}>
      <div className={styles.tileValue}>{value}</div>
      <div className={styles.tileLabel}>{label}</div>
    </div>
  );
}

const NONE = '—';

function StatsPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const param = searchParams.get('range');
  const range: StatsRange = isStatsRange(param) ? param : 'day';
  const { data, isLoading, isFetching, error, refetch } = useStats(range);
  const colors = useChartColors();

  const handleRangeChange = (next: StatsRange) =>
    setSearchParams(next === 'day' ? {} : { range: next }, { replace: true });

  const content = (() => {
    if (!data) {
      return null;
    }

    const { bounds, stats } = data;
    const intervalMs = stats.intervalSeconds * 1000;
    const samples = samplesOf(stats);
    const gaps = findGaps(samples.map((s) => s.time), bounds.from, bounds.to, intervalMs, firstSampleOf(stats));
    const { rows, segments } = networkSegments(samples, bounds.to, intervalMs);
    const summary = summarize(stats);
    const offKey = gaps.length > 0 ? [{ label: 'XG off', color: colors.off, hatched: true }] : [];
    const chart = { bounds, samples, intervalSeconds: stats.intervalSeconds, gaps, colors, offKey };

    return (
      <>
        {samples.length === 0 ? (
          <Alert kind={kinds.INFO}>
            No samples in this range: XG takes one every 5 minutes while it runs.
          </Alert>
        ) : null}

        <div className={styles.tiles}>
          <Tile label="Downloaded" value={summary ? formatDecimalBytes(summary.downloaded) : NONE} />
          <Tile
            label="Average Speed"
            value={summary ? `${formatDecimalBytes(summary.averageSpeed)}/s` : NONE}
          />
          <Tile
            label="Networks Connected"
            value={summary ? `${summary.networksConnected} / ${summary.networks}` : NONE}
          />
          <Tile label="Bots Online" value={summary ? summary.botsOnline.toLocaleString('en') : NONE} />
          <Tile label="Packets Known" value={summary ? summary.packets.toLocaleString('en') : NONE} />
        </div>

        <DownloadedChart {...chart} />

        <NetworksChart bounds={bounds} rows={rows} segments={segments} gaps={gaps} colors={colors} />

        <div className={styles.pair}>
          <CatalogueChart {...chart} title="Bots Online" value={(sample) => sample.botsOnline} />
          <CatalogueChart {...chart} title="Packets Known" value={(sample) => sample.packets} />
        </div>
      </>
    );
  })();

  return (
    <PageContent title="Stats">
      <PageToolbar>
        <ToolbarItem
          id="refresh"
          priority={1}
          groupId="left"
          label="Refresh"
          iconName={icons.REFRESH}
          spinningName={icons.REFRESH}
          isSpinning={isFetching}
          onPress={() => refetch()}
        />
      </PageToolbar>

      <PageContentBody>
        <PageHeading
          scope="System"
          title="Stats"
          actions={<RangeSelector range={range} onChange={handleRangeChange} />}
        />

        {isLoading ? <LoadingIndicator /> : null}
        {error && !data ? <Alert kind={kinds.DANGER}>Could not load the stats: {error.message}</Alert> : null}

        <div className={styles.stats}>{content}</div>
      </PageContentBody>
    </PageContent>
  );
}

export default StatsPage;
