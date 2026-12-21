import React, { useCallback, useState } from 'react';
import { useClearNotifications, useNotifications } from 'Api/hooks';
import { NotificationType, XgNotification } from 'Api/types';
import Alert from 'Components/Alert';
import Icon from 'Components/Icon';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import FilterMenu from 'Components/Menu/FilterMenu';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableOptionsModal from 'Components/Table/TableOptions/TableOptionsModal';
import TablePager from 'Components/Table/TablePager';
import TableRowButton from 'Components/Table/TableRowButton';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { Filter } from 'Filters/Filter';
import usePage from 'Helpers/Hooks/usePage';
import { align, icons, kinds } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import { TableOptionsChangePayload } from 'typings/Table';
import breakableName from 'Utilities/String/breakableName';
import {
  setEventOption,
  setEventOptions,
  setEventSort,
  useEventOptions,
} from './eventOptionsStore';
import styles from './EventsPage.module.css';
import LogsTableDetailsModal from './LogsTableDetailsModal';

// as Sonarr's System/Events/useEvents.ts; XG filters by the key, /notifications?level=
const FILTERS: Filter[] = [
  { key: 'all', label: 'All', filters: [] },
  { key: 'info', label: 'Info', filters: [{ key: 'level', value: 'info', type: 'equal' }] },
  { key: 'warning', label: 'Warning', filters: [{ key: 'level', value: 'warning', type: 'equal' }] },
  { key: 'error', label: 'Error', filters: [{ key: 'level', value: 'error', type: 'equal' }] },
];

// The headers of the old interface (js/i18n/en.js, Notification_Header_<n>)
const EVENT_TEXT: Record<NotificationType, string> = {
  none: 'Event',
  packetCompleted: 'Packet is complete',
  packetIncomplete: 'Packet is not complete',
  packetBroken: 'Packet is broken',
  packetFileMismatch: 'Packet does not match the file',
  packetNameDifferent: 'Packet has another name than expected',
  packetRequested: 'Packet was requested',
  packetRemoved: 'Packet was removed from the queue',
  fileCompleted: 'File is complete',
  fileFinishFailed: 'File could not be finished',
  serverConnected: 'Server is connected',
  serverConnectFailed: 'Server could not be connected',
  channelJoined: 'Channel joined',
  channelJoinFailed: 'Channel could not be joined',
  channelBanned: 'Banned from the channel',
  channelParted: 'Channel parted',
  channelKicked: 'Kicked from the channel',
  botConnected: 'Packet is downloading',
  botConnectFailed: 'Packet could not be downloaded',
  botSubmittedWrongData: 'Bot sent wrong data',
  // Minimum Free Space, no old header
  downloadsPaused: 'Downloads paused',
  downloadsResumed: 'Downloads resumed',
  packetTooBig: 'Packet does not fit on the disk',
};

// Sonarr's LogsTableRow.tsx: info, warn, error and debug
const LEVEL_ICONS = {
  info: icons.INFO,
  warning: icons.DANGER,
  error: icons.BUG,
  debug: icons.INFO,
};

function eventText(type: string) {
  // a type of a newer XG: its name in words
  return (
    EVENT_TEXT[type as NotificationType] ??
    type.replace(/([A-Z])/g, ' $1').toLowerCase().replace(/^./, (c) => c.toUpperCase())
  );
}

// A packet of its bot, a channel of its server: "name (parent)"
function objectNames(notification: XgNotification) {
  return [
    [notification.objectName1, notification.parentName1],
    [notification.objectName2, notification.parentName2],
  ]
    .filter(([name]) => name)
    .map(([name, parent]) => (parent ? `${name} (${parent})` : String(name)))
    .join(', ');
}

// XG keeps no message of an event: the one of the details is the row, the event and its names
function eventMessage(notification: XgNotification) {
  const names = objectNames(notification);
  return names ? `${eventText(notification.type)}: ${names}` : eventText(notification.type);
}

function EventsPage() {
  const { columns, pageSize, sortKey, sortDirection, selectedFilterKey } = useEventOptions();
  const { page, goToPage } = usePage('events');
  const [isTableOptionsModalOpen, setIsTableOptionsModalOpen] = useState(false);
  const [isClearModalOpen, setIsClearModalOpen] = useState(false);
  // the event whose details are shown, as Sonarr's LogsTableRow opens them on a click
  const [details, setDetails] = useState<XgNotification | null>(null);
  const clear = useClearNotifications();
  const { data, isLoading, error, isFetching, refetch } = useNotifications({
    page,
    pageSize,
    sortDirection,
    level: String(selectedFilterKey),
  });

  const totalPages = data ? Math.max(1, Math.ceil(data.totalRecords / pageSize)) : 1;
  const goTo = (target: number) => goToPage(Math.min(Math.max(target, 1), totalPages));

  // as Sonarr: back to the first page, where the newest events are
  const handleRefreshPress = () => (page === 1 ? refetch() : goToPage(1));

  const handleClearConfirmed = () => {
    setIsClearModalOpen(false);
    clear.mutate(undefined, { onSuccess: () => goToPage(1) });
  };

  // a filter leaves fewer pages: from the first one
  const handleFilterSelect = (key: string | number) => {
    setEventOption('selectedFilterKey', key);
    goToPage(1);
  };

  const handleSortPress = useCallback((name: string, direction?: SortDirection) => {
    setEventSort({ sortKey: name, sortDirection: direction });
  }, []);

  const handleTableOptionChange = (payload: TableOptionsChangePayload) => {
    setEventOptions(payload);

    if (payload.pageSize) {
      goToPage(1);
    }
  };

  return (
    <PageContent title="Events">
      <PageToolbar>
        <ToolbarItem
          id="refresh"
          priority={1}
          groupId="left"
          label="Refresh"
          iconName={icons.REFRESH}
          spinningName={icons.REFRESH}
          isSpinning={isFetching}
          onPress={handleRefreshPress}
        />

        <ToolbarItem
          id="clear"
          priority={1}
          groupId="left"
          label="Clear"
          iconName={icons.CLEAR}
          isSpinning={clear.isPending}
          onPress={() => setIsClearModalOpen(true)}
        />

        <PageToolbarSpacer />

        <ToolbarItem
          id="options"
          priority={2}
          groupId="right"
          label="Options"
          iconName={icons.TABLE}
          onPress={() => setIsTableOptionsModalOpen(true)}
        />

        <ToolbarItem id="filter" pinned={true}>
          <FilterMenu
            alignMenu={align.RIGHT}
            selectedFilterKey={selectedFilterKey}
            filters={FILTERS}
            customFilters={[]}
            onFilterSelect={handleFilterSelect}
          />
        </ToolbarItem>
      </PageToolbar>

      <PageContentBody>
        <PageHeading scope="System" title="Events" />

        {isLoading ? <LoadingIndicator /> : null}
        {error ? <Alert kind={kinds.DANGER}>Could not load the events: {error.message}</Alert> : null}
        {clear.error ? (
          <Alert kind={kinds.DANGER}>Could not clear the events: {clear.error.message}</Alert>
        ) : null}
        {!error && data && data.totalRecords === 0 ? (
          <Alert kind={kinds.INFO}>No events found</Alert>
        ) : null}
        {!error && data && data.totalRecords > 0 ? (
          <div>
            <Table
              columns={columns}
              pageSize={pageSize}
              sortKey={sortKey}
              sortDirection={sortDirection}
              onSortPress={handleSortPress}
            >
              <TableBody>
                {data.records.map((notification) => {
                  const level = notification.level ?? 'debug';

                  return (
                    <TableRowButton key={notification.guid} onPress={() => setDetails(notification)}>
                      {/* in the order of the columns, as Sonarr's LogsTableRow */}
                      {columns.map(({ name, isVisible }) => {
                        if (!isVisible) {
                          return null;
                        }

                        switch (name) {
                          case 'level':
                            return (
                              <TableRowCell key={name} className={styles.level}>
                                <Icon
                                  className={styles[level]}
                                  name={LEVEL_ICONS[level] ?? icons.INFO}
                                  title={level}
                                />
                              </TableRowCell>
                            );
                          case 'time':
                            return <RelativeDateCell key={name} date={notification.time} data-label="Time" />;
                          case 'type':
                            return (
                              <TableRowCell key={name} data-cell="name">
                                {eventText(notification.type)}
                              </TableRowCell>
                            );
                          case 'objects':
                            return (
                              <TableRowCell key={name} className={styles.objects} data-cell="wide">
                                {breakableName(objectNames(notification))}
                              </TableRowCell>
                            );
                          default:
                            return null;
                        }
                      })}
                    </TableRowButton>
                  );
                })}
              </TableBody>
            </Table>

            <TablePager
              page={page}
              totalPages={totalPages}
              totalRecords={data.totalRecords}
              isFetching={isFetching}
              onPageSelect={goTo}
            />
          </div>
        ) : null}
      </PageContentBody>

      <ConfirmModal
        isOpen={isClearModalOpen}
        kind={kinds.DANGER}
        title="Clear Events"
        message="Are you sure you want to clear all events?"
        confirmLabel="Clear"
        onConfirm={handleClearConfirmed}
        onCancel={() => setIsClearModalOpen(false)}
      />

      <LogsTableDetailsModal
        isOpen={details !== null}
        message={details ? eventMessage(details) : ''}
        reason={details?.reason}
        onModalClose={() => setDetails(null)}
      />

      <TableOptionsModal
        isOpen={isTableOptionsModalOpen}
        canModifyColumns={false}
        columns={columns}
        pageSize={pageSize}
        onTableOptionChange={handleTableOptionChange}
        onModalClose={() => setIsTableOptionsModalOpen(false)}
      />
    </PageContent>
  );
}

export default EventsPage;
