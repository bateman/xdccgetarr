// What the networks answered (their bots' search commands and xdcc.eu), as
// Sonarr's interactive search shows an indexer search: sorted and filtered here,
// in the order XG sends until a column is picked.
import React, { useCallback, useMemo, useState } from 'react';
import { useGrabRelease, useReleases } from 'Api/hooks';
import { Release } from 'Api/types';
import Alert from 'Components/Alert';
import TextInput from 'Components/Form/TextInput';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import { applySort } from 'Helpers/Hooks/useOptionsStore';
import { kinds } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import { InputChanged } from 'typings/inputs';
import sortByValue, { SortValues } from 'Utilities/Array/sortByValue';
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
const SORT_VALUES: SortValues<Release> = {
  title: (release) => release.title,
  age: (release) => release.age ?? Number.MAX_SAFE_INTEGER,
  size: (release) => release.size,
};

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

interface ReleaseSort {
  sortKey?: string;
  sortDirection: SortDirection;
}

interface NetworkResultsProps {
  term: string;
  onAskNetworksPress: () => void;
}

function NetworkResults({ term, onAskNetworksPress }: NetworkResultsProps) {
  const { data, error, isFetching, isPaused } = useReleases(term);
  const [filter, setFilter] = useState('');
  // as Sonarr's release store: for as long as the results are shown
  const [sort, setSort] = useState<ReleaseSort>({
    sortKey: undefined,
    sortDirection: 'ascending',
  });

  // Sonarr's Filter releases by title, on what the sort left
  const releases = useMemo(() => {
    const sorted = sortByValue(data ?? [], SORT_VALUES, sort.sortKey, sort.sortDirection);
    const trimmedFilter = filter.trim().toLowerCase();

    return trimmedFilter
      ? sorted.filter((release) => release.title.toLowerCase().includes(trimmedFilter))
      : sorted;
  }, [data, sort, filter]);

  const handleSortPress = useCallback((sortKey: string, sortDirection?: SortDirection) => {
    setSort((current) => applySort(current, sortKey, sortDirection) as ReleaseSort);
  }, []);

  const handleFilterChange = useCallback(({ value }: InputChanged<string>) => {
    setFilter(value);
  }, []);

  // the first answer, or waiting to ask: TanStack pauses a query while the browser
  // says it is offline. Asking again keeps the rows, and their grab buttons
  if (isPaused || (isFetching && !data)) {
    return <LoadingIndicator />;
  }

  if (error && !data) {
    return <SearchError error={error} />;
  }

  // a link or a reload with ?mode=networks: the networks wait for the button
  if (!data) {
    return (
      <div className={styles.emptyState}>
        <div className={styles.emptyTitle}>Ask the networks for '{term}'</div>
        <div className={styles.emptyBody}>
          Their bots and xdcc.eu are asked only when you press the button.
          <div className={styles.emptyAction}>
            <Button kind={kinds.PRIMARY} onPress={onAskNetworksPress}>
              Ask the networks
            </Button>
          </div>
        </div>
      </div>
    );
  }

  // asking again failed: the last answer stays under it
  const errorAlert = error ? (
    <div className={styles.resultsError}>
      <Alert kind={kinds.DANGER}>{error.message}</Alert>
    </div>
  ) : null;

  if (data.length === 0) {
    return (
      <>
        {errorAlert}
        <NoResults term={term}>No bot on the networks has it.</NoResults>
      </>
    );
  }

  return (
    <div className={styles.searchResults}>
      {errorAlert}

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
