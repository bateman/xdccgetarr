// What the networks answered (their bots' search commands and xdcc.eu), as
// Sonarr's interactive search shows an indexer search: sorted and filtered here,
// in the order XG sends until a column is picked.
import React, { useCallback, useMemo, useState } from 'react';
import { useGrabRelease, useReleases } from 'Api/hooks';
import { Release } from 'Api/types';
import Alert from 'Components/Alert';
import TextInput from 'Components/Form/TextInput';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import { kinds } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import { InputChanged } from 'typings/inputs';
import ReleaseActions from './ReleaseActions';
import { NoResults, ResultsLabel, SearchError } from './SearchStates';
import SearchResultRow from './SearchResultRow';
import styles from './SearchPage.module.css';

const releaseColumns: Column[] = [
  { name: 'title', label: 'Release', isSortable: true, isVisible: true },
  { name: 'age', label: 'Age', isSortable: true, isVisible: true },
  { name: 'size', label: 'Size', isSortable: true, isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

// as Sonarr's SORT_PREDICATES; an age XG does not know goes last
const SORT_VALUES: Record<string, (release: Release) => string | number> = {
  title: (release) => release.title,
  age: (release) => release.age ?? Number.MAX_SAFE_INTEGER,
  size: (release) => release.size,
};

export function sortReleases(
  releases: Release[],
  sortKey?: string,
  sortDirection: SortDirection = 'ascending'
) {
  const value = sortKey ? SORT_VALUES[sortKey] : undefined;

  if (!value) {
    return releases;
  }

  const direction = sortDirection === 'descending' ? -1 : 1;

  return [...releases].sort((a, b) => {
    const x = value(a);
    const y = value(b);
    const order =
      typeof x === 'number' && typeof y === 'number'
        ? x - y
        : String(x).localeCompare(String(y), undefined, { numeric: true, sensitivity: 'base' });

    return order * direction;
  });
}

function ReleaseRow({ release }: { release: Release }) {
  const grab = useGrabRelease();

  return (
    <SearchResultRow
      title={release.title}
      botName={release.botName}
      packetId={release.packetId}
      channelName={release.channelName}
      serverName={release.serverName}
      age={release.age}
      size={release.size}
      actions={
        <ReleaseActions
          title={release.title}
          isGrabbing={grab.isPending}
          isGrabbed={grab.isSuccess}
          grabError={grab.error?.message}
          onGrabPress={() => grab.mutate(release.guid)}
        />
      }
    />
  );
}

function NetworkResults({ term }: { term: string }) {
  const { data, error, isFetching } = useReleases(term);
  const [filter, setFilter] = useState('');
  const [sort, setSort] = useState<{ sortKey?: string; sortDirection: SortDirection }>({
    sortDirection: 'ascending',
  });

  // Sonarr's Filter releases by title, on what the sort left
  const releases = useMemo(() => {
    const sorted = sortReleases(data ?? [], sort.sortKey, sort.sortDirection);
    const trimmedFilter = filter.trim().toLowerCase();

    return trimmedFilter
      ? sorted.filter((release) => release.title.toLowerCase().includes(trimmedFilter))
      : sorted;
  }, [data, sort, filter]);

  const handleSortPress = useCallback((sortKey: string, sortDirection?: SortDirection) => {
    setSort((current) => ({
      sortKey,
      sortDirection:
        sortDirection ??
        (current.sortKey === sortKey && current.sortDirection === 'ascending'
          ? 'descending'
          : 'ascending'),
    }));
  }, []);

  const handleFilterChange = useCallback(({ value }: InputChanged<string>) => {
    setFilter(value);
  }, []);

  if (isFetching) {
    return <LoadingIndicator />;
  }

  if (!data) {
    return <SearchError error={error} />;
  }

  if (data.length === 0) {
    return <NoResults term={term}>No bot on the networks has it.</NoResults>;
  }

  return (
    <div className={styles.searchResults}>
      <div className={styles.resultsBar}>
        <ResultsLabel count={releases.length} />

        <div className={styles.filterInput}>
          <TextInput
            name="releaseFilter"
            value={filter}
            placeholder="Filter releases by title"
            aria-label="Filter releases by title"
            onChange={handleFilterChange}
          />
        </div>
      </div>

      {releases.length === 0 ? (
        <Alert kind={kinds.WARNING}>All results are hidden by the applied filter</Alert>
      ) : (
        <Table
          columns={releaseColumns}
          sortKey={sort.sortKey}
          sortDirection={sort.sortDirection}
          onSortPress={handleSortPress}
        >
          <TableBody>
            {releases.map((release) => (
              <ReleaseRow key={release.guid} release={release} />
            ))}
          </TableBody>
        </Table>
      )}

      {releases.length > 0 && releases.length !== data.length ? (
        <div className={styles.filteredMessage}>Some results are hidden by the applied filter</div>
      ) : null}
    </div>
  );
}

export default NetworkResults;
