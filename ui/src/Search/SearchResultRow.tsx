// A packet or a release found by the search, after Sonarr's
// InteractiveSearch/InteractiveSearchReleaseRow.tsx: the name with where it is
// under it (bot, pack, channel, network), its age and size, and the grab button.
import React from 'react';
import Label from 'Components/Label';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import TableRow from 'Components/Table/TableRow';
import { useUiSettings } from 'Settings/UI/uiSettings';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatAge from 'Utilities/Number/formatAge';
import formatBytes from 'Utilities/Number/formatBytes';
import breakableName from 'Utilities/String/breakableName';
import styles from './SearchResultRow.module.css';

interface SearchResultRowProps {
  title: string;
  botName?: string | null;
  packetId: number;
  channelName?: string | null;
  serverName?: string | null;
  isOffline?: boolean;
  // seconds, null when not known
  age?: number | null;
  size: number;
  actions: React.ReactNode;
}

function SearchResultRow({
  title,
  botName,
  packetId,
  channelName,
  serverName,
  isOffline = false,
  age,
  size,
  actions,
}: SearchResultRowProps) {
  const { longDateFormat, timeFormat } = useUiSettings();
  const published = age == null ? '' : formatDateTime(Date.now() - age * 1000, longDateFormat, timeFormat);

  return (
    <TableRow>
      <TableRowCell className={styles.release} data-cell="name">
        <div className={styles.title}>{breakableName(title)}</div>

        <div className={styles.details}>
          <span className={styles.source}>
            {botName} #{packetId} · {channelName} ({serverName})
          </span>

          {isOffline ? <Label title="The bot is not in its channel now">Offline</Label> : null}
        </div>
      </TableRowCell>

      <TableRowCell className={styles.age} title={published} data-label="Age">
        {formatAge(age)}
      </TableRowCell>

      <TableRowCell className={styles.size} data-label="Size">
        {formatBytes(size)}
      </TableRowCell>

      <TableRowCell className={styles.actions} data-cell="actions">
        {actions}
      </TableRowCell>
    </TableRow>
  );
}

export default SearchResultRow;
