// A finished job, after Sonarr's Activity/History/HistoryRow.tsx: its state, what it
// was, and the details button that opens HistoryDetailsModal.
import React, { useCallback, useState } from 'react';
import { HistoryItem } from 'Api/types';
import IconButton from 'Components/Link/IconButton';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import TableRow from 'Components/Table/TableRow';
import { icons } from 'Helpers/Props';
import formatBytes from 'Utilities/Number/formatBytes';
import breakableName from 'Utilities/String/breakableName';
import HistoryDetailsModal from './HistoryDetailsModal';
import HistoryEventTypeCell from './HistoryEventTypeCell';
import styles from './HistoryRow.module.css';

interface HistoryRowProps {
  item: HistoryItem;
  columns: Column[];
}

function HistoryRow({ item, columns }: HistoryRowProps) {
  const [isDetailsModalOpen, setIsDetailsModalOpen] = useState(false);

  const handleDetailsPress = useCallback(() => {
    setIsDetailsModalOpen(true);
  }, []);

  const handleDetailsModalClose = useCallback(() => {
    setIsDetailsModalOpen(false);
  }, []);

  const detailsLabel = `Details for ${item.name}`;

  return (
    <TableRow>
      {columns.map((column) => {
        const { name, isVisible } = column;

        if (!isVisible) {
          return null;
        }

        switch (name) {
          case 'status':
            return <HistoryEventTypeCell key={name} status={item.status} />;
          case 'name':
            return (
              <TableRowCell key={name} data-cell="name">
                <span className={styles.name}>{breakableName(item.name)}</span>
              </TableRowCell>
            );
          case 'category':
            return (
              <TableRowCell key={name} data-label="Category">
                {item.category}
              </TableRowCell>
            );
          case 'client':
            return (
              <TableRowCell key={name} data-label="Client">
                {item.client}
              </TableRowCell>
            );
          case 'size':
            return (
              <TableRowCell key={name} data-label="Size">
                {formatBytes(item.size)}
              </TableRowCell>
            );
          case 'completed':
            return <RelativeDateCell key={name} date={item.completed} data-label="Date" />;
          case 'details':
            return (
              <TableRowCell key={name} className={styles.details} data-cell="actions">
                <IconButton
                  name={icons.INFO}
                  title={detailsLabel}
                  aria-label={detailsLabel}
                  size={16}
                  onPress={handleDetailsPress}
                />
              </TableRowCell>
            );
          default:
            return null;
        }
      })}

      <HistoryDetailsModal
        isOpen={isDetailsModalOpen}
        item={item}
        onModalClose={handleDetailsModalClose}
      />
    </TableRow>
  );
}

export default HistoryRow;
