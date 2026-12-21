// System → Log Files, as Sonarr's System/Logs/LogFiles: the files of XG's logs folder,
// newest first, each to open or download, and Clear. XG has no updater, so no Updater
// Log Files menu. The files come with the API's header, as the log is behind the login.
import React, { useCallback } from 'react';
import { apiBlob } from 'Api/client';
import { useClearLogFiles, useLogFiles, useSystemStatus } from 'Api/hooks';
import { LogFile } from 'Api/types';
import Alert from 'Components/Alert';
import Link from 'Components/Link/Link';
import linkStyles from 'Components/Link/Link.module.css';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import styles from './LogFilesPage.module.css';

const columns: Column[] = [
  { name: 'filename', label: 'Filename', isVisible: true },
  { name: 'lastWriteTime', label: 'Last Write Time', isVisible: true },
  { name: 'download', label: '', isVisible: true },
];

function filePath(file: LogFile) {
  return `/log/file/${encodeURIComponent(file.filename)}`;
}

// a new tab at once, while the click still counts as one (a popup blocker would stop it later)
async function openFile(file: LogFile) {
  const tab = window.open('', '_blank');

  try {
    const blob = await apiBlob(filePath(file));
    const url = URL.createObjectURL(new Blob([blob], { type: 'text/plain;charset=utf-8' }));

    if (tab) {
      tab.location.href = url;
    }
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  } catch {
    tab?.close();
  }
}

async function downloadFile(file: LogFile) {
  const blob = await apiBlob(filePath(file));
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = file.filename;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

function logsFolder(appData: string | undefined) {
  if (!appData) {
    return 'the logs folder of XG';
  }

  const separator = appData.includes('\\') && !appData.includes('/') ? '\\' : '/';

  return `${appData.replace(/[\\/]+$/, '')}${separator}logs`;
}

function LogFilesPage() {
  const { data, isLoading, isFetching, error, refetch } = useLogFiles();
  const { data: status } = useSystemStatus();
  const clear = useClearLogFiles();

  const handleRefreshPress = useCallback(() => {
    refetch();
  }, [refetch]);

  const handleClearPress = useCallback(() => {
    clear.mutate();
  }, [clear]);

  return (
    <PageContent title="Log Files">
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
          onPress={handleClearPress}
        />
      </PageToolbar>

      <PageContentBody>
        <PageHeading scope="System" title="Log Files" />

        <Alert className={styles.location}>
          <div>Log files are located in: {logsFolder(status?.appData)}</div>
          <div>
            The log level defaults to &apos;Info&apos; and can be changed in{' '}
            <Link to="/settings/general">General Settings</Link>
          </div>
        </Alert>

        {isLoading ? <LoadingIndicator /> : null}
        {error ? <Alert kind={kinds.DANGER}>Could not load the log files: {error.message}</Alert> : null}
        {clear.error ? (
          <Alert kind={kinds.DANGER}>Could not clear the log files: {clear.error.message}</Alert>
        ) : null}

        {data && data.length > 0 ? (
          <div>
            <Table columns={columns}>
              <TableBody>
                {data.map((file) => (
                  <TableRow key={file.filename}>
                    <TableRowCell>
                      <Link onPress={() => openFile(file)} title={`Open ${file.filename}`}>
                        {file.filename}
                      </Link>
                    </TableRowCell>
                    <RelativeDateCell date={file.lastWriteTime} />
                    <TableRowCell className={styles.download}>
                      <Link className={linkStyles.to} onPress={() => downloadFile(file)}>
                        Download
                      </Link>
                    </TableRowCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
        ) : null}

        {data && data.length === 0 ? <Alert kind={kinds.INFO}>No log files</Alert> : null}
      </PageContentBody>
    </PageContent>
  );
}

export default LogFilesPage;
