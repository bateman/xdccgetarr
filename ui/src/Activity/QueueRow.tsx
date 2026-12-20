// A download of the queue, after Sonarr's Activity/Queue/QueueRow.tsx: the status
// icon (getQueueStatus.ts), the time left (TimeLeftCell.tsx), the progress bar
// without text and the remove button, for XG's files.
import React from 'react';
import { XgFile } from 'Api/types';
import Icon from 'Components/Icon';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import ProgressBar from 'Components/ProgressBar';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import TableSelectCell from 'Components/Table/Cells/TableSelectCell';
import Column from 'Components/Table/Column';
import TableRow from 'Components/Table/TableRow';
import { icons } from 'Helpers/Props';
import { SelectStateInputProps } from 'typings/props';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';
import formatBytes from 'Utilities/Number/formatBytes';
import { formatSpeed, percent } from 'Utilities/Number/format';
import breakableName from 'Utilities/String/breakableName';
import styles from './QueueRow.module.css';

interface QueueRowProps {
  file: XgFile;
  columns: Column[];
  isSelected: boolean;
  isRemoving: boolean;
  onSelectedChange: (options: SelectStateInputProps<string>) => void;
  onRemovePress: (file: XgFile) => void;
}

function QueueRow({
  file,
  columns,
  isSelected,
  isRemoving,
  onSelectedChange,
  onRemovePress,
}: QueueRowProps) {
  const { guid, name, size, currentSize, state } = file;
  // a part kept for a resume waits for its bot
  const isDownloading = state === 'downloading';
  const progress = percent(currentSize, size);
  const timeLeft = isDownloading ? formatTimeSpan(file.timeMissing) : '';
  const removeFromQueueLabel = `Remove ${name} from queue`;

  return (
    <TableRow>
      <TableSelectCell
        id={guid}
        isSelected={isSelected}
        onSelectedChange={onSelectedChange}
      />

      {columns.map((column) => {
        if (!column.isVisible) {
          return null;
        }

        switch (column.name) {
          case 'status':
            return (
              <TableRowCell key={column.name} className={styles.status}>
                <Icon
                  name={isDownloading ? icons.DOWNLOADING : icons.QUEUED}
                  title={isDownloading ? 'Downloading' : 'Queued'}
                />
              </TableRowCell>
            );
          case 'name':
            return (
              <TableRowCell key={column.name} data-cell="name">
                <span className={styles.name}>{breakableName(name)}</span>
              </TableRowCell>
            );
          case 'category':
            return (
              <TableRowCell key={column.name} data-label="For">
                {file.arrJob ? file.arrJob.category : 'manual'}
              </TableRowCell>
            );
          case 'botName':
            return (
              <TableRowCell key={column.name} data-label="Bot">
                {file.botName}
              </TableRowCell>
            );
          case 'size':
            return (
              <TableRowCell key={column.name} data-label="Size">
                {formatBytes(size)}
              </TableRowCell>
            );
          case 'speed':
            return (
              <TableRowCell key={column.name} data-label="Speed">
                {formatSpeed(file.speed)}
              </TableRowCell>
            );
          case 'timeMissing':
            return timeLeft ? (
              <TableRowCell
                key={column.name}
                className={styles.timeLeft}
                data-label="Time Left"
                title={`${formatBytes(size - currentSize)} / ${formatBytes(size)}`}
              >
                {timeLeft}
              </TableRowCell>
            ) : (
              <TableRowCell key={column.name} className={styles.timeLeft} data-label="Time Left">
                -
              </TableRowCell>
            );
          case 'progress':
            return (
              <TableRowCell key={column.name} className={styles.progress} data-cell="wide">
                {progress ? (
                  <ProgressBar
                    ariaLabel={`Download progress for ${name}`}
                    progress={progress}
                    title={`${progress.toFixed(1)}%`}
                  />
                ) : null}
              </TableRowCell>
            );
          case 'actions':
            return (
              <TableRowCell key={column.name} className={styles.actions} data-cell="actions">
                <SpinnerIconButton
                  name={icons.REMOVE}
                  title={removeFromQueueLabel}
                  aria-label={removeFromQueueLabel}
                  isSpinning={isRemoving}
                  onPress={() => onRemovePress(file)}
                />
              </TableRowCell>
            );
          default:
            return null;
        }
      })}
    </TableRow>
  );
}

export default QueueRow;
