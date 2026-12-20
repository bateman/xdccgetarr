// The packets XG knows that match the term, searched as it is typed: XG sorts and
// pages them; offline bots only when the filter asks for them. A saved search adds
// the size a packet must exceed.
import React, { useCallback, useState } from 'react';
import { usePackets, useDownloadPacket } from 'Api/hooks';
import { Packet } from 'Api/types';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TablePager from 'Components/Table/TablePager';
import { Filter } from 'Filters/Filter';
import { kinds } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import formatBytes from 'Utilities/Number/formatBytes';
import ReleaseActions from './ReleaseActions';
import { NoResults, ResultsLabel, SearchError } from './SearchStates';
import SearchResultRow from './SearchResultRow';
import { setSearchSort, useSearchOptions } from './searchOptionsStore';
import styles from './SearchPage.module.css';

const PAGE_SIZE = 50;

// The sort keys /api/v1/packets accepts (PacketHandler.SortKeys); any other is a 400
export const PACKET_SORT_KEYS = ['name', 'id', 'size', 'lastUpdated', 'lastMentioned'];

export const packetColumns: Column[] = [
  { name: 'name', label: 'Release', isSortable: true, isVisible: true },
  { name: 'age', label: 'Age', isSortable: true, isVisible: true },
  { name: 'size', label: 'Size', isSortable: true, isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

// The age is the time since the bot started to offer the file: a young packet has
// a late lastUpdated, so the API sorts the other way round
export function packetSort(sortKey: string, sortDirection: SortDirection) {
  if (sortKey !== 'age') {
    return { sortKey, sortDirection };
  }

  return {
    sortKey: 'lastUpdated',
    sortDirection: sortDirection === 'ascending' ? 'descending' : 'ascending',
  } as const;
}

export const FILTERS: Filter[] = [
  { key: 'all', label: 'All', filters: [] },
  { key: 'excludeOfflineBots', label: 'Exclude Offline Bots', filters: [] },
];

// seconds since the bot started to offer the file, as the API's release has it
function packetAge(packet: Packet) {
  const date = packet.lastUpdated ?? packet.lastMentioned;
  const time = date ? Date.parse(date) : NaN;

  return Number.isNaN(time) ? null : Math.max(0, (Date.now() - time) / 1000);
}

function PacketRow({ packet }: { packet: Packet }) {
  const download = useDownloadPacket();

  return (
    <SearchResultRow
      title={packet.name}
      botName={packet.botName}
      packetId={packet.id}
      channelName={packet.channelName}
      serverName={packet.serverName}
      isOffline={!packet.connected}
      age={packetAge(packet)}
      size={packet.size}
      actions={
        <ReleaseActions
          title={packet.name}
          isGrabbing={download.isPending}
          // in XG's queue already: asking again would change nothing
          isGrabbed={download.isSuccess || packet.enabled}
          isDisabled={packet.enabled}
          grabError={download.error?.message}
          onGrabPress={() => download.mutate(packet.guid)}
        />
      }
    />
  );
}

interface KnownPacketsProps {
  term: string;
  // bytes a packet must be larger than; 0 for any
  size: number;
  onAskNetworksPress: () => void;
}

function KnownPackets({ term, size, onAskNetworksPress }: KnownPacketsProps) {
  const { selectedFilterKey, sortKey, sortDirection } = useSearchOptions();
  // another filter (the heading's menu) starts again on the first page
  const [paging, setPaging] = useState({ filterKey: selectedFilterKey, page: 1 });
  const page = paging.filterKey === selectedFilterKey ? paging.page : 1;
  const setPage = (next: number) => setPaging({ filterKey: selectedFilterKey, page: next });
  const { data, error, isPending, isFetching } = usePackets({
    term,
    page,
    pageSize: PAGE_SIZE,
    ...packetSort(sortKey, sortDirection),
    offline: selectedFilterKey === 'all',
    size,
  });
  const sizeDetail = size > 0 ? `Larger than ${formatBytes(size)}` : undefined;

  const totalPages = data ? Math.max(1, Math.ceil(data.totalRecords / PAGE_SIZE)) : 1;

  const handleSortPress = useCallback(
    (name: string, direction?: SortDirection) => {
      setSearchSort({ sortKey: name, sortDirection: direction });
      setPaging({ filterKey: selectedFilterKey, page: 1 });
    },
    [selectedFilterKey]
  );

  // no rows yet: fetching, or waiting while the browser says it is offline
  if (isPending) {
    return <LoadingIndicator />;
  }

  if (!data) {
    return <SearchError error={error} />;
  }

  return (
    <div className={styles.searchResults}>
      <div className={styles.resultsBar}>
        <ResultsLabel count={data.totalRecords} detail={sizeDetail} />
      </div>

      {data.totalRecords === 0 ? (
        <NoResults term={term}>
          {sizeDetail ? `No known packet ${sizeDetail.toLowerCase()} matches.` : 'No known packet matches.'}
          {selectedFilterKey === 'excludeOfflineBots'
            ? ' Packets of offline bots are hidden: Filter → All shows them.'
            : null}{' '}
          Ask the networks: it searches the bots and xdcc.eu as a Prowlarr search does.
          <div className={styles.emptyAction}>
            <Button kind={kinds.PRIMARY} onPress={onAskNetworksPress}>
              Ask the networks
            </Button>
          </div>
        </NoResults>
      ) : (
        <>
          <Table
            columns={packetColumns}
            sortKey={sortKey}
            sortDirection={sortDirection}
            onSortPress={handleSortPress}
          >
            <TableBody>
              {data.records.map((packet) => (
                <PacketRow key={packet.guid} packet={packet} />
              ))}
            </TableBody>
          </Table>

          <TablePager
            page={Math.min(page, totalPages)}
            totalPages={totalPages}
            totalRecords={data.totalRecords}
            isFetching={isFetching}
            onPageSelect={(next) => setPage(Math.min(Math.max(next, 1), totalPages))}
          />
        </>
      )}
    </div>
  );
}

export default KnownPackets;
