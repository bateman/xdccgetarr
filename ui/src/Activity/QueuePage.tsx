import React from 'react';
import { useFiles, useRemoveFile } from 'Api/hooks';
import Alert from 'Components/Alert';
import IconButton from 'Components/Link/IconButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import ProgressBar from 'Components/ProgressBar';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import { formatBytes, formatDuration, formatSpeed, percent } from 'Utilities/Number/format';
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
  const { data, isLoading, error } = useFiles();
  const remove = useRemoveFile();

  return (
    <PageContent title="Queue">
      <PageContentBody>
        {isLoading ? <LoadingIndicator /> : null}
        {error ? <Alert kind={kinds.DANGER}>Could not load the queue: {error.message}</Alert> : null}
        {remove.error ? (
          <Alert kind={kinds.DANGER}>Could not remove the download: {remove.error.message}</Alert>
        ) : null}
        {data && data.length === 0 ? <div className={styles.empty}>Nothing is downloading.</div> : null}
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
                  <TableRowCell data-label="Time left">{formatDuration(file.timeMissing)}</TableRowCell>
                  <TableRowCell data-cell="actions">
                    <IconButton
                      name={icons.REMOVE}
                      title="Remove"
                      isDisabled={remove.isPending}
                      onPress={() => {
                        if (window.confirm(`Stop and remove ${file.name}?`)) {
                          remove.mutate(file.guid);
                        }
                      }}
                    />
                  </TableRowCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default QueuePage;
