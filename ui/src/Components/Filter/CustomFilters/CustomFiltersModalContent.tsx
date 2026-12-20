/* modified for XDCCGetarr on 2026-12-20: the custom filters are saved searches; selecting one is the page's business, not the modal's. */
import React from 'react';
import Button from 'Components/Link/Button';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { CustomFilter as CustomFilterModel } from 'Filters/Filter';
import translate from 'Utilities/String/translate';
import CustomFilter from './CustomFilter';
import styles from './CustomFiltersModalContent.module.css';

interface CustomFiltersModalContentProps {
  customFilters: CustomFilterModel[];
  onAddCustomFilter: () => void;
  onEditCustomFilter: (id: string) => void;
  onModalClose: () => void;
}

function CustomFiltersModalContent({
  customFilters,
  onAddCustomFilter,
  onEditCustomFilter,
  onModalClose,
}: CustomFiltersModalContentProps) {
  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>{translate('CustomFilters')}</ModalHeader>

      <ModalBody>
        {customFilters.length > 0 ? (
          <div className={styles.bordered}>
            {customFilters.map((customFilter) => {
              return (
                <CustomFilter
                  key={customFilter.id}
                  id={customFilter.id}
                  label={customFilter.label}
                  onEditPress={onEditCustomFilter}
                />
              );
            })}
          </div>
        ) : null}

        <div className={styles.addButtonContainer}>
          <Button onPress={onAddCustomFilter}>
            {translate('AddCustomFilter')}
          </Button>
        </div>
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Close')}</Button>
      </ModalFooter>
    </ModalContent>
  );
}

export default CustomFiltersModalContent;
