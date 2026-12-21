// Based on Sonarr's System/Backup/Backups.tsx and BackupRow.tsx (GPL-3.0-or-later):
// Backup Now, Restore Backup, and the backups with their type, size, time, Restore
// and Delete. XG has no commands: Backup Now is a POST that answers once the zip is
// written. A name downloads its zip after it asks for the web password (DownloadBackupModal).
import React, { useCallback, useState } from 'react';
import { useBackupNow, useBackups, useDeleteBackup } from 'Api/hooks';
import { Backup } from 'Api/types';
import Alert from 'Components/Alert';
import Icon from 'Components/Icon';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import linkStyles from 'Components/Link/Link.module.css';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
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
import formatBytes from 'Utilities/Number/formatBytes';
import DownloadBackupModal from './DownloadBackupModal';
import RestoreBackupModal from './RestoreBackupModal';
import styles from './BackupsPage.module.css';

const columns: Column[] = [
  { name: 'type', label: '', isVisible: true },
  { name: 'name', label: 'Name', isVisible: true },
  { name: 'size', label: 'Size', isVisible: true },
  { name: 'time', label: 'Time', isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

function typeIcon(type: Backup['type']) {
  if (type === 'manual') {
    return { name: icons.INTERACTIVE, title: 'Manual' };
  }
  return { name: icons.SCHEDULED, title: 'Scheduled' };
}

function BackupRow({ backup }: { backup: Backup }) {
  const remove = useDeleteBackup();
  const [isDownloadModalOpen, setIsDownloadModalOpen] = useState(false);
  const [isRestoreModalOpen, setIsRestoreModalOpen] = useState(false);
  const [isConfirmDeleteModalOpen, setIsConfirmDeleteModalOpen] = useState(false);
  const { name, size, time } = backup;
  const type = typeIcon(backup.type);
  const restoreLabel = `Restore backup ${name}`;
  const deleteLabel = `Delete backup ${name}`;

  const handleConfirmDeletePress = useCallback(() => {
    remove.mutate(backup.id, { onSuccess: () => setIsConfirmDeleteModalOpen(false) });
  }, [remove, backup.id]);

  return (
    <TableRow>
      <TableRowCell className={styles.type}>
        <Icon name={type.name} title={type.title} />
      </TableRowCell>

      <TableRowCell>
        {/* link-coloured as Sonarr's <Link to>; it opens the password prompt first */}
        <Link className={linkStyles.to} onPress={() => setIsDownloadModalOpen(true)}>
          {name}
        </Link>
      </TableRowCell>

      <TableRowCell>{formatBytes(size)}</TableRowCell>

      <RelativeDateCell date={time} />

      <TableRowCell className={styles.actions}>
        <IconButton
          title={restoreLabel}
          aria-label={restoreLabel}
          name={icons.RESTORE}
          onPress={() => setIsRestoreModalOpen(true)}
        />

        <IconButton
          title={deleteLabel}
          aria-label={deleteLabel}
          name={icons.DELETE}
          onPress={() => setIsConfirmDeleteModalOpen(true)}
        />
      </TableRowCell>

      <DownloadBackupModal
        isOpen={isDownloadModalOpen}
        backup={backup}
        onModalClose={() => setIsDownloadModalOpen(false)}
      />

      <RestoreBackupModal
        isOpen={isRestoreModalOpen}
        id={backup.id}
        name={name}
        onModalClose={() => setIsRestoreModalOpen(false)}
      />

      <ConfirmModal
        isOpen={isConfirmDeleteModalOpen}
        kind={kinds.DANGER}
        title={deleteLabel}
        message={
          <>
            Are you sure you want to delete the backup &apos;{name}&apos;?
            {remove.error ? <Alert kind={kinds.DANGER}>{remove.error.message}</Alert> : null}
          </>
        }
        confirmLabel="Delete"
        isSpinning={remove.isPending}
        onConfirm={handleConfirmDeletePress}
        onCancel={() => setIsConfirmDeleteModalOpen(false)}
      />
    </TableRow>
  );
}

function BackupsPage() {
  const { data, isLoading, error } = useBackups();
  const backupNow = useBackupNow();
  const [isRestoreModalOpen, setIsRestoreModalOpen] = useState(false);

  return (
    <PageContent title="Backups">
      <PageToolbar>
        <ToolbarItem
          id="backup-now"
          priority={1}
          groupId="left"
          label="Backup Now"
          iconName={icons.BACKUP}
          isSpinning={backupNow.isPending}
          onPress={() => backupNow.mutate()}
        />

        <ToolbarItem
          id="restore-backup"
          priority={1}
          groupId="left"
          label="Restore Backup"
          iconName={icons.RESTORE}
          onPress={() => setIsRestoreModalOpen(true)}
        />
      </PageToolbar>

      <PageContentBody>
        <PageHeading scope="System" title="Backups" />

        {isLoading ? <LoadingIndicator /> : null}
        {error ? <Alert kind={kinds.DANGER}>Unable to load backups: {error.message}</Alert> : null}
        {backupNow.error ? <Alert kind={kinds.DANGER}>The backup failed: {backupNow.error.message}</Alert> : null}
        {data && data.length === 0 ? <Alert kind={kinds.INFO}>No backups are available</Alert> : null}

        {data && data.length > 0 ? (
          <Table columns={columns}>
            <TableBody>
              {data.map((backup) => (
                <BackupRow key={backup.id} backup={backup} />
              ))}
            </TableBody>
          </Table>
        ) : null}
      </PageContentBody>

      <RestoreBackupModal isOpen={isRestoreModalOpen} onModalClose={() => setIsRestoreModalOpen(false)} />
    </PageContent>
  );
}

export default BackupsPage;
