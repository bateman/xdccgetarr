// Based on Sonarr's Settings/DownloadClients/RemotePathMappings/EditRemotePathMappingModal(Content).tsx
// (GPL-3.0-or-later), modified for XDCCGetarr on 2026-12-21: a category and its folder below the
// Download Folder instead of a host, a remote and a local path; the rows are a list of xg.config,
// saved as a whole with PUT /config, so a row is named by its place, not an id. No folder browser.
import React, { useState } from 'react';
import { useSaveConfig } from 'Api/hooks';
import { CategoryFolder } from 'Api/types';
import Alert from 'Components/Alert';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import TextInput from 'Components/Form/TextInput';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { kinds, sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import styles from '../EditModal.module.css';
import folderStyles from './CategoryFolders.module.css';

// as XG checks them: a plain name, and a folder below the Download Folder
export function categoryError(category: string, others: CategoryFolder[]) {
  const name = category.trim();

  if (!name || name === '*') {
    return 'Required';
  }

  if (name.length > 64 || name.startsWith('.') || !/^[A-Za-z0-9 _.-]+$/.test(name)) {
    return "Letters, digits, spaces, '.', '_' and '-', not starting with '.'";
  }

  if (others.some((row) => row.category.toLowerCase() === name.toLowerCase())) {
    return 'This category has a folder already';
  }

  return undefined;
}

export function folderError(folder: string) {
  const path = folder.trim();

  if (!path) {
    return 'Required';
  }

  // a format character (a right-to-left mark, a zero-width space) shows another name than the one written
  if (/\p{Cc}|\p{Cf}/u.test(path)) {
    return 'Without control or format characters';
  }

  if (/^([/\\~]|[A-Za-z]:)/.test(path) || path.split(/[/\\]/).includes('..')) {
    return "Relative to the Download Folder: not absolute, and without '..'";
  }

  return undefined;
}

interface EditCategoryFolderModalContentProps {
  rows: CategoryFolder[];
  // the row edited; none: a new one
  index?: number;
  onModalClose: () => void;
  onDeletePress?: () => void;
}

function EditCategoryFolderModalContent({ rows, index, onModalClose, onDeletePress }: EditCategoryFolderModalContentProps) {
  const save = useSaveConfig();
  const row = index === undefined ? undefined : rows[index];
  const [category, setCategory] = useState(row?.category ?? '');
  const [folder, setFolder] = useState(row?.folder ?? '');
  // checked once Save was pressed, as Sonarr's validation
  const [isChecked, setIsChecked] = useState(false);

  const others = rows.filter((_, i) => i !== index);
  const errors = { category: categoryError(category, others), folder: folderError(folder) };
  const hasErrors = !!errors.category || !!errors.folder;

  const handleSavePress = () => {
    setIsChecked(true);

    if (hasErrors || save.isPending) {
      return;
    }

    const next = { category: category.trim(), folder: folder.trim() };
    const categoryFolders = index === undefined ? [...rows, next] : rows.map((r, i) => (i === index ? next : r));

    save.mutate({ categoryFolders }, { onSuccess: onModalClose });
  };

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>{row ? 'Edit Category Folder' : 'Add Category Folder'}</ModalHeader>

      <ModalBody className={styles.body}>
        {save.error ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {save.error.message}
          </Alert>
        ) : null}

        <FormRow>
          <FormLabel name="category" hasError={isChecked && !!errors.category}>
            Category
          </FormLabel>
          <FormInputHelpText text="The category of XG in the download client of Sonarr, Radarr or Prowlarr, e.g. tv" />
          <div>
            <TextInput
              id="category"
              name="category"
              value={category}
              autoFocus={!row}
              hasError={isChecked && !!errors.category}
              onChange={({ value }) => setCategory(value)}
            />
            <FormInputHelpText text={isChecked ? errors.category : undefined} isError={true} />
          </div>
        </FormRow>

        <FormRow>
          <FormLabel name="folder" hasError={isChecked && !!errors.folder}>
            {translate('Folder')}
          </FormLabel>
          <FormInputHelpText text="Relative to the Download Folder, e.g. tv or Series/TV; XG creates it" />
          <div>
            <div className={folderStyles.folderInput}>
              <span className={folderStyles.slash}>/</span>
              <TextInput
                id="folder"
                name="folder"
                value={folder}
                hasError={isChecked && !!errors.folder}
                onChange={({ value }) => setFolder(value)}
              />
            </div>
            <FormInputHelpText text={isChecked ? errors.folder : undefined} isError={true} />
          </div>
        </FormRow>
      </ModalBody>

      <ModalFooter>
        {row ? (
          <Button className={styles.deleteButton} kind={kinds.DANGER} onPress={onDeletePress}>
            {translate('Delete')}
          </Button>
        ) : null}

        <Button onPress={onModalClose}>{translate('Cancel')}</Button>

        <SpinnerButton isSpinning={save.isPending} onPress={handleSavePress}>
          {translate('Save')}
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

interface EditCategoryFolderModalProps extends EditCategoryFolderModalContentProps {
  isOpen: boolean;
}

function EditCategoryFolderModal({ isOpen, onModalClose, ...otherProps }: EditCategoryFolderModalProps) {
  return (
    <Modal size={sizes.MEDIUM} isOpen={isOpen} onModalClose={onModalClose}>
      {/* a new form every time it opens */}
      {isOpen ? <EditCategoryFolderModalContent {...otherProps} onModalClose={onModalClose} /> : null}
    </Modal>
  );
}

export default EditCategoryFolderModal;
