/* modified for XDCCGetarr on 2026-12-20: no drag handle and no move up/down (no @dnd-kit): a column is shown or hidden, never moved. */
import classNames from 'classnames';
import React from 'react';
import CheckInput from 'Components/Form/CheckInput';
import { CheckInputChanged } from 'typings/inputs';
import Column, { IsModifiable } from '../Column';
import styles from './TableOptionsColumn.module.css';

interface TableOptionsColumnProps {
  name: string;
  label: Column['label'];
  isVisible: boolean;
  isModifiable: IsModifiable;
  onVisibleChange: (change: CheckInputChanged) => void;
}

function TableOptionsColumn({
  name,
  label,
  isVisible,
  isModifiable,
  onVisibleChange,
}: TableOptionsColumnProps) {
  const resolvedLabel = typeof label === 'function' ? label() : label;

  return (
    <div className={styles.columnContainer}>
      <div className={classNames(styles.column, !isVisible && styles.hidden)}>
        <label className={styles.label}>
          <CheckInput
            containerClassName={styles.checkContainer}
            name={name}
            value={isVisible}
            isDisabled={isModifiable !== 'enabled'}
            onChange={onVisibleChange}
          />
          {resolvedLabel}
        </label>
      </div>
    </div>
  );
}

export default TableOptionsColumn;
