import React, { useState } from 'react';
import { REMOVE_FILE, useFiles, usePendingGuids, useRemoveFile } from 'Api/hooks';
import { XgFile } from 'Api/types';
import Alert from 'Components/Alert';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import ProgressBar from 'Components/ProgressBar';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';
import { formatBytes, formatSpeed, percent } from 'Utilities/Number/format';
import breakableName from 'Utilities/String/breakableName';
import styles from './QueuePage.module.css';

const columns: Column[] = [
  { name: 'name', label: 'Name', isVisible: true },
  { name: 'category', label: 'For', isVisible: true },
  { name: 'botName', label: 'Bot', isVisible: true },
  { name: 'progress', label: 'Progress', isVisible: true },
  { name: 'size', label: 'Size', isVisible: true },
  { name: 'speed', label: 'Speed', isVisible: true },
  { name: 'timeMissing', label: 'Time left', isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

function QueuePage() {
  // the download waiting for the user's answer; the queue stops refreshing
  // meanwhile, as Sonarr's does while one of its modals is open
  const [toRemove, setToRemove] = useState<XgFile | null>(null);
  const [isRefreshing, setIsRefreshing] = useState(false);
  const { data, isLoading, error, refetch } = useFiles({ isPaused: !!toRemove });
  const remove = useRemoveFile();
  const removing = usePendingGuids(REMOVE_FILE);

  const handleRefreshPress = () => {
    setIsRefreshing(true);
    refetch().finally(() => setIsRefreshing(false));
  };

  const handleRemoveConfirmed = () => {
    if (toRemove) {
      remove.mutate(toRemove.guid);
    }

    setToRemove(null);
  };

  return (
    <PageContent title="Queue">
      <PageToolbar>
        <ToolbarItem
          id="refresh"
          priority={1}
          groupId="left"
          label="Refresh"
          iconName={icons.REFRESH}
          isSpinning={isLoading || isRefreshing}
          onPress={handleRefreshPress}
        />
      </PageToolbar>

      <PageContentBody>
        <PageHeading scope="Activity" title="Queue" />

        {isLoading ? <LoadingIndicator /> : null}
        {error && !data ? <Alert kind={kinds.DANGER}>Failed to load Queue</Alert> : null}
        {remove.error ? (
          <Alert kind={kinds.DANGER}>Could not remove the download: {remove.error.message}</Alert>
        ) : null}
        {data && data.length === 0 ? <Alert kind={kinds.INFO}>Queue is empty</Alert> : null}
        {data && data.length > 0 ? (
          <Table columns={columns}>
            <TableBody>
              {data.map((file) => (
                <TableRow key={file.guid}>
                  <TableRowCell data-cell="name">
                    <span className={styles.name}>{breakableName(file.name)}</span>
                  </TableRowCell>
                  <TableRowCell data-label="For">{file.arrJob ? file.arrJob.category : 'manual'}</TableRowCell>
                  <TableRowCell data-label="Bot">{file.botName}</TableRowCell>
                  <TableRowCell data-cell="wide">
                    <div className={styles.progress}>
                      <ProgressBar
                      progress={percent(file.currentSize, file.size)}
                      title={file.state}
                      kind={kinds.PRIMARY}
                      showText={true}
                      />
                    </div>
                  </TableRowCell>
                  <TableRowCell data-label="Size">
                    {formatBytes(file.currentSize)} / {formatBytes(file.size)}
                  </TableRowCell>
                  <TableRowCell data-label="Speed">{formatSpeed(file.speed)}</TableRowCell>
                  <TableRowCell data-label="Time left">{formatTimeSpan(file.timeMissing) || '-'}</TableRowCell>
                  <TableRowCell data-cell="actions">
                    <SpinnerIconButton
                      name={icons.REMOVE}
                      title="Remove from queue"
                      aria-label={`Remove ${file.name} from queue`}
                      isSpinning={removing.includes(file.guid)}
                      onPress={() => setToRemove(file)}
                    />
                  </TableRowCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        ) : null}
      </PageContentBody>

      <ConfirmModal
        isOpen={!!toRemove}
        kind={kinds.DANGER}
        title={`Remove - ${toRemove?.name ?? ''}`}
        message={<>Are you sure you want to remove &apos;{breakableName(toRemove?.name ?? '')}&apos; from the queue?</>}
        confirmLabel="Remove"
        onConfirm={handleRemoveConfirmed}
        onCancel={() => setToRemove(null)}
      />
    </PageContent>
  );
}

export default QueuePage;
