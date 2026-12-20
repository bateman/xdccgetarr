/* modified for XDCCGetarr on 2026-12-20: no column reordering (no @dnd-kit), only page size and visible columns (the columns help text in en.ts drops "and which order they appear in"); NumberInput instead of FormInput (its id links the label), no Form around them (no validation messages to show). */
import React, { useCallback, useEffect, useState } from 'react';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import NumberInput from 'Components/Form/NumberInput';
import Button from 'Components/Link/Button';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { CheckInputChanged, InputChanged } from 'typings/inputs';
import { TableOptionsChangePayload } from 'typings/Table';
import translate from 'Utilities/String/translate';
import Column from '../Column';
import TableOptionsColumn from './TableOptionsColumn';
import styles from './TableOptionsModal.module.css';

export interface TableOptionsModalProps {
  isOpen: boolean;
  columns: Column[];
  pageSize?: number;
  maxPageSize?: number;
  canModifyColumns?: boolean;
  optionsComponent?: React.ElementType;
  onTableOptionChange: (payload: TableOptionsChangePayload) => void;
  onModalClose: () => void;
}

function TableOptionsModal({
  isOpen,
  columns,
  canModifyColumns = true,
  optionsComponent: OptionsComponent,
  pageSize: propsPageSize,
  maxPageSize = 250,
  onTableOptionChange,
  onModalClose,
}: TableOptionsModalProps) {
  const [pageSize, setPageSize] = useState(propsPageSize);
  const [pageSizeError, setPageSizeError] = useState<string | null>(null);

  const hasPageSize = !!propsPageSize;

  const handlePageSizeChange = useCallback(
    ({ value }: InputChanged<number | null>) => {
      let error: string | null = null;

      if (value === null || value < 5) {
        error = translate('TablePageSizeMinimum', {
          minimumValue: '5',
        });
      } else if (value > maxPageSize) {
        error = translate('TablePageSizeMaximum', {
          maximumValue: `${maxPageSize}`,
        });
      } else {
        onTableOptionChange({ pageSize: value });
      }

      setPageSize(value ?? 0);
      setPageSizeError(error);
    },
    [maxPageSize, onTableOptionChange]
  );

  const handleVisibleChange = useCallback(
    ({ name, value }: CheckInputChanged) => {
      const newColumns = columns.map((column) => {
        if (column.name === name) {
          return {
            ...column,
            isVisible: value,
          };
        }

        return column;
      });

      onTableOptionChange({ columns: newColumns });
    },
    [columns, onTableOptionChange]
  );

  useEffect(() => {
    setPageSize(propsPageSize);
  }, [propsPageSize]);

  return (
    <Modal isOpen={isOpen} onModalClose={onModalClose}>
      {isOpen ? (
        <ModalContent onModalClose={onModalClose}>
          <ModalHeader>{translate('TableOptions')}</ModalHeader>

          <ModalBody>
            <div>
              {hasPageSize ? (
                <FormRow>
                  <FormLabel>{translate('TablePageSize')}</FormLabel>

                  <FormInputHelpText
                    text={translate('TablePageSizeHelpText')}
                  />
                  {pageSizeError ? (
                    <FormInputHelpText text={pageSizeError} isError={true} />
                  ) : null}
                  <NumberInput
                    id="pageSize"
                    type="number"
                    name="pageSize"
                    value={pageSize || 0}
                    onChange={handlePageSizeChange}
                  />
                </FormRow>
              ) : null}

              {OptionsComponent ? (
                <OptionsComponent onTableOptionChange={onTableOptionChange} />
              ) : null}

              {canModifyColumns ? (
                <div className={styles.columnsSection}>
                  <FormLabel>{translate('TableColumns')}</FormLabel>
                  <FormInputHelpText text={translate('TableColumnsHelpText')} />

                  <div className={styles.columns}>
                    {columns.map((column) => {
                      const {
                        name,
                        label,
                        columnLabel,
                        isVisible,
                        isModifiable = 'enabled',
                      } = column;

                      return (
                        <TableOptionsColumn
                          key={name}
                          name={name}
                          label={columnLabel ?? label}
                          isVisible={isVisible}
                          isModifiable={isModifiable}
                          onVisibleChange={handleVisibleChange}
                        />
                      );
                    })}
                  </div>
                </div>
              ) : null}
            </div>
          </ModalBody>
          <ModalFooter>
            <Button onPress={onModalClose}>{translate('Close')}</Button>
          </ModalFooter>
        </ModalContent>
      ) : null}
    </Modal>
  );
}

export default TableOptionsModal;
