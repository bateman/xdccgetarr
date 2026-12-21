// Based on Sonarr's Components/Table/Cells/RelativeDateCell.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-20: the cell's other props (data-label) passed
// through, a date may be null.
// modified for XDCCGetarr on 2026-12-21: the UI settings of UiSettingsProvider.
import React from 'react';
import { useUiSettings } from 'Settings/UI/uiSettings';
import formatDateTime from 'Utilities/Date/formatDateTime';
import getRelativeDate from 'Utilities/Date/getRelativeDate';
import TableRowCell, { TableRowCellProps } from './TableRowCell';
import styles from './RelativeDateCell.module.css';

interface RelativeDateCellProps extends Omit<TableRowCellProps, 'children'> {
  className?: string;
  date?: string | null;
  includeSeconds?: boolean;
  includeTime?: boolean;
  component?: React.ElementType;
}

function RelativeDateCell(props: RelativeDateCellProps) {
  const {
    className = styles.cell,
    date,
    includeSeconds = false,
    includeTime = false,
    component: Component = TableRowCell,
    ...otherProps
  } = props;

  const { showRelativeDates, shortDateFormat, longDateFormat, timeFormat } = useUiSettings();

  if (!date) {
    return <Component className={className} {...otherProps} />;
  }

  return (
    <Component
      className={className}
      title={formatDateTime(date, longDateFormat, timeFormat, {
        includeSeconds,
        includeRelativeDay: !showRelativeDates,
      })}
      {...otherProps}
    >
      {getRelativeDate({
        date,
        shortDateFormat,
        showRelativeDates,
        timeFormat,
        includeSeconds,
        includeTime,
        timeForToday: true,
      })}
    </Component>
  );
}

export default RelativeDateCell;
