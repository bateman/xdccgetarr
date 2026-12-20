// Based on Sonarr's Components/Table/Cells/RelativeDateCell.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-20: no UI settings (Sonarr's default formats,
// relative dates on), the cell's other props (data-label) passed through, a date
// may be null.
import React from 'react';
import formatDateTime from 'Utilities/Date/formatDateTime';
import getRelativeDate from 'Utilities/Date/getRelativeDate';
import TableRowCell, { TableRowCellProps } from './TableRowCell';
import styles from './RelativeDateCell.module.css';

interface RelativeDateCellProps extends Omit<TableRowCellProps, 'children'> {
  className?: string;
  date?: string | null;
  component?: React.ElementType;
}

function RelativeDateCell(props: RelativeDateCellProps) {
  const {
    className = styles.cell,
    date,
    component: Component = TableRowCell,
    ...otherProps
  } = props;

  if (!date) {
    return <Component className={className} {...otherProps} />;
  }

  return (
    <Component className={className} title={formatDateTime(date)} {...otherProps}>
      {getRelativeDate(date)}
    </Component>
  );
}

export default RelativeDateCell;
