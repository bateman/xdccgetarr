/* modified for XDCCGetarr on 2026-12-20: the states of XG's jobs instead of Sonarr's event types: completed, failed, and active (not finished). */
import React from 'react';
import { HistoryItem } from 'Api/types';
import Icon from 'Components/Icon';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import styles from './HistoryEventTypeCell.module.css';

type HistoryStatus = HistoryItem['status'];

function getIconName(status: HistoryStatus) {
  switch (status) {
    case 'completed':
      return icons.DOWNLOADED;
    case 'failed':
      return icons.DOWNLOADING;
    default:
      return icons.DOWNLOADING;
  }
}

function getIconKind(status: HistoryStatus) {
  switch (status) {
    case 'failed':
      return kinds.DANGER;
    default:
      return kinds.DEFAULT;
  }
}

export function getTooltip(status: HistoryStatus) {
  switch (status) {
    case 'completed':
      return 'Download completed';
    case 'failed':
      return 'Download failed';
    default:
      return 'Downloading';
  }
}

interface HistoryEventTypeCellProps {
  status: HistoryStatus;
}

function HistoryEventTypeCell({ status }: HistoryEventTypeCellProps) {
  const iconName = getIconName(status);
  const iconKind = getIconKind(status);
  const tooltip = getTooltip(status);

  return (
    <TableRowCell className={styles.cell} title={tooltip}>
      <Icon name={iconName} kind={iconKind} size={16} />
    </TableRowCell>
  );
}

export default HistoryEventTypeCell;
