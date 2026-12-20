// The Custom Filters of the Search page, after Sonarr's Components/Filter/FilterModal.tsx
// and InteractiveSearchFilterModal.tsx: the list of the saved searches, or the builder of
// one. Without any, the builder comes first.
import React, { useCallback, useState } from 'react';
import CustomFiltersModalContent from 'Components/Filter/CustomFilters/CustomFiltersModalContent';
import Modal from 'Components/Modal/Modal';
import { CustomFilter } from 'Filters/Filter';
import SavedSearchModalContent from './SavedSearchModalContent';

interface SearchFilterModalProps {
  isOpen: boolean;
  customFilters: CustomFilter[];
  // the search on the page, for a new one
  term: string;
  size: number;
  onSavedSearchSelect: (term: string, size: number) => void;
  onModalClose: () => void;
}

function SearchFilterModal({
  isOpen,
  customFilters,
  term,
  size,
  onSavedSearchSelect,
  onModalClose,
}: SearchFilterModalProps) {
  const [id, setId] = useState<null | string>(null);
  const [filterBuilder, setFilterBuilder] = useState(false);
  const isBuilder = filterBuilder || customFilters.length === 0;

  const handleAddCustomFilter = useCallback(() => {
    setFilterBuilder(true);
  }, []);

  const handleEditCustomFilter = useCallback((id: string) => {
    setId(id);
    setFilterBuilder(true);
  }, []);

  const handleModalClose = useCallback(() => {
    setId(null);
    setFilterBuilder(false);
    onModalClose();
  }, [onModalClose]);

  // back to the list, or closed when there is none to go back to
  const handleCancelPress = useCallback(() => {
    if (customFilters.length > 0) {
      setId(null);
      setFilterBuilder(false);
    } else {
      handleModalClose();
    }
  }, [customFilters.length, handleModalClose]);

  return (
    <Modal isOpen={isOpen} onModalClose={handleModalClose}>
      {isBuilder ? (
        <SavedSearchModalContent
          // a new builder for another search
          key={id ?? 'new'}
          customFilter={customFilters.find((filter) => filter.id === id)}
          term={term}
          size={size}
          onSaved={onSavedSearchSelect}
          onCancelPress={handleCancelPress}
          onModalClose={handleModalClose}
        />
      ) : (
        <CustomFiltersModalContent
          customFilters={customFilters}
          onAddCustomFilter={handleAddCustomFilter}
          onEditCustomFilter={handleEditCustomFilter}
          onModalClose={handleModalClose}
        />
      )}
    </Modal>
  );
}

export default SearchFilterModal;
