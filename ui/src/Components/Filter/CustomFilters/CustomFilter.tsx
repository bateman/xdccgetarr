/* modified for XDCCGetarr on 2026-12-20: deletes a saved search of XG (by guid), shows why a delete failed; nothing to unselect after it. */
import React, { useCallback } from 'react';
import { useDeleteSavedSearch } from 'Api/hooks';
import IconButton from 'Components/Link/IconButton';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import { icons, kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import styles from './CustomFilter.module.css';

interface CustomFilterProps {
  id: string;
  label: string;
  onEditPress: (id: string) => void;
}

function CustomFilter({ id, label, onEditPress }: CustomFilterProps) {
  const { mutate: deleteCustomFilter, isPending: isDeleting, error: deleteError } =
    useDeleteSavedSearch(id);
  const editLabel = translate('EditCustomFilterName', { name: label });
  const removeLabel = translate('RemoveCustomFilterName', { name: label });

  const handleEditPress = useCallback(() => {
    onEditPress(id);
  }, [id, onEditPress]);

  const handleRemovePress = useCallback(() => {
    deleteCustomFilter();
  }, [deleteCustomFilter]);

  return (
    <div className={styles.customFilter}>
      <div className={styles.label}>{label}</div>

      <div className={styles.actions}>
        <IconButton
          name={icons.EDIT}
          title={editLabel}
          aria-label={editLabel}
          onPress={handleEditPress}
        />

        <SpinnerIconButton
          title={deleteError ? deleteError.message : removeLabel}
          aria-label={removeLabel}
          name={icons.REMOVE}
          kind={deleteError ? kinds.DANGER : undefined}
          isSpinning={isDeleting}
          onPress={handleRemovePress}
        />
      </div>
    </div>
  );
}

export default CustomFilter;
