/* modified for XDCCGetarr on 2026-12-20: the temporary and download folders of GET /diskspace, a folder whose space is not known shows why, the load error as an alert, the table kept on screen while it refreshes, rows as cards on phones. */
import React from 'react';
import { useDiskSpace } from 'Api/hooks';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ProgressBar from 'Components/ProgressBar';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import { kinds, sizes } from 'Helpers/Props';
import { Kind } from 'Helpers/Props/kinds';
import formatBytes from 'Utilities/Number/formatBytes';
import styles from './DiskSpace.module.css';

const columns: Column[] = [
  {
    name: 'path',
    label: 'Location',
    isVisible: true,
  },
  {
    name: 'freeSpace',
    label: 'Free Space',
    isVisible: true,
  },
  {
    name: 'totalSpace',
    label: 'Total Space',
    isVisible: true,
  },
  {
    name: 'progress',
    label: '',
    isVisible: true,
  },
];

// Sonarr's colours: more than 80% used is a warning, more than 90% danger
export function diskUsageKind(diskUsage: number): Kind {
  if (diskUsage > 90) {
    return kinds.DANGER;
  }

  if (diskUsage > 80) {
    return kinds.WARNING;
  }

  return 'primary';
}

function DiskSpace() {
  const { isLoading, data, error } = useDiskSpace();

  return (
    <FieldSet legend="Disk Space">
      {isLoading ? <LoadingIndicator /> : null}

      {error && !data ? <Alert kind={kinds.DANGER}>Unable to load disk space</Alert> : null}

      {data ? (
        <Table columns={columns}>
          <TableBody>
            {data.map((item) => {
              const { freeSpace, totalSpace } = item;

              if (freeSpace == null || !totalSpace) {
                return (
                  <TableRow key={`${item.label}:${item.path}`}>
                    <TableRowCell data-cell="name">
                      {item.path}

                      {item.label && ` (${item.label})`}
                    </TableRowCell>

                    <TableRowCell className={styles.error} colSpan={3} data-cell="wide">
                      {item.error ?? 'Unknown'}
                    </TableRowCell>
                  </TableRow>
                );
              }

              const diskUsage = 100 - (freeSpace / totalSpace) * 100;

              return (
                <TableRow key={`${item.label}:${item.path}`}>
                  <TableRowCell data-cell="name">
                    {item.path}

                    {item.label && ` (${item.label})`}
                  </TableRowCell>

                  <TableRowCell className={styles.space} data-label="Free Space">
                    {formatBytes(freeSpace)}
                  </TableRowCell>

                  <TableRowCell className={styles.space} data-label="Total Space">
                    {formatBytes(totalSpace)}
                  </TableRowCell>

                  <TableRowCell className={styles.space} data-cell="wide">
                    <ProgressBar
                      progress={diskUsage}
                      kind={diskUsageKind(diskUsage)}
                      size={sizes.MEDIUM}
                      title={`${diskUsage.toFixed(1)}% used`}
                    />
                  </TableRowCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      ) : null}
    </FieldSet>
  );
}

export default DiskSpace;
