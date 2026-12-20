import React, { FormEvent, useState } from 'react';
import {
  DOWNLOAD_PACKET,
  GRAB_RELEASE,
  PacketQuery,
  useDownloadPacket,
  useGrabRelease,
  usePackets,
  usePendingGuids,
  useReleases,
} from 'Api/hooks';
import Alert from 'Components/Alert';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TablePager from 'Components/Table/TablePager';
import TableRow from 'Components/Table/TableRow';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import formatBytes from 'Utilities/Number/formatBytes';
import breakableName from 'Utilities/String/breakableName';
import styles from './SearchPage.module.css';

const PAGE_SIZE = 50;

// The sort keys /api/v1/packets accepts (ApiV1Module.SortKeys); any other is a 400
export const PACKET_SORT_KEYS = ['name', 'id', 'size', 'lastUpdated', 'lastMentioned'];

export const packetColumns: Column[] = [
  { name: 'connected', label: '', isVisible: true },
  { name: 'name', label: 'Name', isVisible: true, isSortable: true },
  { name: 'size', label: 'Size', isVisible: true, isSortable: true },
  { name: 'botName', label: 'Bot', isVisible: true },
  { name: 'channelName', label: 'Channel', isVisible: true },
  { name: 'lastMentioned', label: 'Last seen', isVisible: true, isSortable: true },
  { name: 'actions', label: '', isVisible: true },
];

const releaseColumns: Column[] = [
  { name: 'title', label: 'Name', isVisible: true },
  { name: 'size', label: 'Size', isVisible: true },
  { name: 'botName', label: 'Bot', isVisible: true },
  { name: 'channelName', label: 'Channel', isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

function PacketResults({ term }: { term: string }) {
  const [params, setParams] = useState<Omit<PacketQuery, 'term'>>({
    page: 1,
    pageSize: PAGE_SIZE,
    sortKey: 'name',
    sortDirection: 'ascending',
    offline: false,
  });
  const { data, error, isFetching } = usePackets({ ...params, term });
  const download = useDownloadPacket();
  const downloading = usePendingGuids(DOWNLOAD_PACKET);

  const totalPages = data ? Math.max(1, Math.ceil(data.totalRecords / PAGE_SIZE)) : 1;
  const goTo = (page: number) =>
    setParams((p) => ({ ...p, page: Math.min(Math.max(page, 1), totalPages) }));

  const handleSort = (sortKey: string, direction?: SortDirection) =>
    setParams((p) => ({
      ...p,
      page: 1,
      sortKey,
      sortDirection:
        direction ??
        (p.sortKey === sortKey && p.sortDirection === 'ascending' ? 'descending' : 'ascending'),
    }));

  return (
    <>
      {error ? <Alert kind={kinds.DANGER}>{error.message}</Alert> : null}
      {download.error ? (
        <Alert kind={kinds.DANGER}>Could not start the download: {download.error.message}</Alert>
      ) : null}
      {data && data.totalRecords === 0 ? (
        <div className={styles.hint}>
          No known packet matches. Ask the networks: it searches the bots and
          xdcc.eu as a Prowlarr search does.
        </div>
      ) : null}
      {data && data.totalRecords > 0 ? (
        <>
          <Table
            columns={packetColumns}
            sortKey={params.sortKey}
            sortDirection={params.sortDirection}
            onSortPress={handleSort}
          >
            <TableBody>
              {data.records.map((packet) => (
                <TableRow key={packet.guid}>
                  <TableRowCell>
                    <Icon
                      name={packet.connected ? icons.CHECK_CIRCLE : icons.CIRCLE}
                      kind={packet.connected ? kinds.SUCCESS : kinds.DEFAULT}
                      title={packet.connected ? 'Bot online' : 'Bot offline'}
                    />
                  </TableRowCell>
                  <TableRowCell data-cell="name">
                    <span className={styles.name}>{breakableName(packet.name)}</span>
                  </TableRowCell>
                  <TableRowCell data-label="Size">{formatBytes(packet.size)}</TableRowCell>
                  <TableRowCell data-label="Bot">
                    {packet.botName} #{packet.id}
                  </TableRowCell>
                  <TableRowCell data-label="Channel">
                    {packet.channelName} ({packet.serverName})
                  </TableRowCell>
                  <RelativeDateCell date={packet.lastMentioned} data-label="Last seen" />
                  <TableRowCell data-cell="actions">
                    <SpinnerIconButton
                      name={packet.enabled ? icons.DOWNLOADING : icons.DOWNLOAD}
                      title={packet.enabled ? 'Queued or downloading' : 'Download'}
                      isDisabled={packet.enabled}
                      isSpinning={downloading.includes(packet.guid)}
                      onPress={() => download.mutate(packet.guid)}
                    />
                  </TableRowCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
          <TablePager
            page={params.page}
            totalPages={totalPages}
            totalRecords={data.totalRecords}
            isFetching={isFetching}
            onFirstPagePress={() => goTo(1)}
            onPreviousPagePress={() => goTo(params.page - 1)}
            onNextPagePress={() => goTo(params.page + 1)}
            onLastPagePress={() => goTo(totalPages)}
            onPageSelect={goTo}
          />
        </>
      ) : null}
    </>
  );
}

function ReleaseResults({ term }: { term: string }) {
  const { data, error, isFetching } = useReleases(term);
  const grab = useGrabRelease();
  const grabbing = usePendingGuids(GRAB_RELEASE);

  if (isFetching) {
    return <LoadingIndicator />;
  }

  return (
    <>
      {error ? <Alert kind={kinds.DANGER}>{error.message}</Alert> : null}
      {grab.error ? (
        <Alert kind={kinds.DANGER}>Could not start the download: {grab.error.message}</Alert>
      ) : null}
      {data && data.length === 0 ? (
        <div className={styles.hint}>No bot on the networks has it.</div>
      ) : null}
      {data && data.length > 0 ? (
        <Table columns={releaseColumns}>
          <TableBody>
            {data.map((release) => (
              <TableRow key={release.guid}>
                <TableRowCell data-cell="name">
                  <span className={styles.name}>{breakableName(release.title)}</span>
                </TableRowCell>
                <TableRowCell data-label="Size">{formatBytes(release.size)}</TableRowCell>
                <TableRowCell data-label="Bot">
                  {release.botName} #{release.packetId}
                </TableRowCell>
                <TableRowCell data-label="Channel">
                  {release.channelName} ({release.serverName})
                </TableRowCell>
                <TableRowCell data-cell="actions">
                  <SpinnerIconButton
                    name={icons.DOWNLOAD}
                    title="Download"
                    isSpinning={grabbing.includes(release.guid)}
                    onPress={() => grab.mutate(release.guid)}
                  />
                </TableRowCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      ) : null}
    </>
  );
}

function SearchPage() {
  const [text, setText] = useState('');
  const [search, setSearch] = useState<{ term: string; where: 'packets' | 'networks' } | null>(null);

  const submit = (where: 'packets' | 'networks') => (event?: FormEvent) => {
    event?.preventDefault();
    if (text.trim().length > 1) {
      setSearch({ term: text.trim(), where });
    }
  };

  return (
    <PageContent title="Search">
      <PageContentBody>
        <PageHeading scope="XDCC" title="Search" />

        <form className={styles.form} onSubmit={submit('packets')} role="search">
          <input
            className={styles.input}
            type="search"
            placeholder="Title, e.g. Buddy 2026 or Alice in Borderland 2x05"
            aria-label="Search term"
            value={text}
            onChange={(event) => setText(event.target.value)}
          />
          <Button kind={kinds.PRIMARY} type="submit" isDisabled={text.trim().length < 2}>
            Search known packets
          </Button>
          <Button
            type="button"
            isDisabled={text.trim().length < 2}
            onPress={() => submit('networks')()}
          >
            Ask the networks
          </Button>
        </form>

        {search?.where === 'packets' ? <PacketResults key={search.term} term={search.term} /> : null}
        {search?.where === 'networks' ? <ReleaseResults term={search.term} /> : null}
      </PageContentBody>
    </PageContent>
  );
}

export default SearchPage;
