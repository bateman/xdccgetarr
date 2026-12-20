import React, { useState } from 'react';
import { useNotifications } from 'Api/hooks';
import { NotificationType, XgNotification } from 'Api/types';
import Alert from 'Components/Alert';
import Icon, { IconKind, IconName } from 'Components/Icon';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TablePager from 'Components/Table/TablePager';
import TableRow from 'Components/Table/TableRow';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import breakableName from 'Utilities/String/breakableName';
import styles from './EventsPage.module.css';

const PAGE_SIZE = 50;

const columns: Column[] = [
  { name: 'kind', label: '', isVisible: true },
  { name: 'time', label: 'Time', isVisible: true },
  { name: 'type', label: 'Event', isVisible: true },
  { name: 'objects', label: 'Name', isVisible: true },
];

type EventKind = 'success' | 'info' | 'warning' | 'danger' | 'default';

// The headers of the old interface (js/i18n/en.js, Notification_Header_<n>)
const EVENT_TEXT: Record<NotificationType, [string, EventKind]> = {
  none: ['Event', 'default'],
  packetCompleted: ['Packet is complete', 'success'],
  packetIncomplete: ['Packet is not complete', 'warning'],
  packetBroken: ['Packet is broken', 'danger'],
  packetFileMismatch: ['Packet does not match the file', 'danger'],
  packetNameDifferent: ['Packet has another name than expected', 'warning'],
  packetRequested: ['Packet was requested', 'info'],
  packetRemoved: ['Packet was removed from the queue', 'warning'],
  fileCompleted: ['File is complete', 'success'],
  fileFinishFailed: ['File could not be finished', 'danger'],
  serverConnected: ['Server is connected', 'success'],
  serverConnectFailed: ['Server could not be connected', 'danger'],
  channelJoined: ['Channel joined', 'success'],
  channelJoinFailed: ['Channel could not be joined', 'danger'],
  channelBanned: ['Banned from the channel', 'danger'],
  channelParted: ['Channel parted', 'default'],
  channelKicked: ['Kicked from the channel', 'danger'],
  botConnected: ['Packet is downloading', 'info'],
  botConnectFailed: ['Packet could not be downloaded', 'danger'],
  botSubmittedWrongData: ['Bot sent wrong data', 'danger'],
};

const KIND_ICONS: Record<EventKind, IconName> = {
  success: icons.CHECK_CIRCLE,
  info: icons.INFO,
  warning: icons.WARNING,
  danger: icons.DANGER,
  default: icons.CIRCLE,
};

function eventText(type: string): { text: string; kind: IconKind; icon: IconName } {
  const known = EVENT_TEXT[type as NotificationType];
  // a type of a newer XG: its name in words
  const [text, kind] = known ?? [
    type.replace(/([A-Z])/g, ' $1').toLowerCase().replace(/^./, (c) => c.toUpperCase()),
    'default',
  ];

  return { text, kind, icon: KIND_ICONS[kind] };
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

function EventsPage() {
  const [page, setPage] = useState(1);
  const { data, isLoading, error, isFetching, refetch } = useNotifications(page, PAGE_SIZE);

  const totalPages = data ? Math.max(1, Math.ceil(data.totalRecords / PAGE_SIZE)) : 1;
  const goTo = (target: number) => setPage(Math.min(Math.max(target, 1), totalPages));

  // as Sonarr: back to the first page, where the newest events are
  const handleRefreshPress = () => (page === 1 ? refetch() : setPage(1));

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
      </PageToolbar>

      <PageContentBody>
        <PageHeading scope="System" title="Events" />

        {isLoading ? <LoadingIndicator /> : null}
        {error ? <Alert kind={kinds.DANGER}>Could not load the events: {error.message}</Alert> : null}
        {!error && data && data.totalRecords === 0 ? (
          <Alert kind={kinds.INFO}>No events found</Alert>
        ) : null}
        {data && data.totalRecords > 0 ? (
          <>
            <Table columns={columns}>
              <TableBody>
                {data.records.map((notification) => {
                  const event = eventText(notification.type);

                  return (
                    <TableRow key={notification.guid}>
                      <TableRowCell>
                        <Icon name={event.icon} kind={event.kind} />
                      </TableRowCell>
                      <RelativeDateCell date={notification.time} data-label="Time" />
                      <TableRowCell data-cell="name">{event.text}</TableRowCell>
                      <TableRowCell className={styles.objects} data-cell="wide">
                        {breakableName(objectNames(notification))}
                      </TableRowCell>
                    </TableRow>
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
          </>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default EventsPage;
