// Based on Sonarr's Settings/DownloadClients/RemotePathMappings/RemotePathMappings.tsx and
// RemotePathMapping.tsx (GPL-3.0-or-later), modified for XDCCGetarr on 2026-12-21: a category and
// its folder; a row is saved at once, as Sonarr's, with PUT /config. Read only when
// XG_CATEGORY_FOLDERS sets them. Folder for Every Category goes with the page's Save.
import React, { ReactNode, useState } from 'react';
import { useSaveConfig } from 'Api/hooks';
import { CategoryFolder } from 'Api/types';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import Icon from 'Components/Icon';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import { icons, kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import EditCategoryFolderModal from './EditCategoryFolderModal';
import styles from './CategoryFolders.module.css';

function CategoryFolderRow({ rows, index, isReadOnly }: { rows: CategoryFolder[]; index: number; isReadOnly: boolean }) {
  const remove = useSaveConfig();
  const [isEditModalOpen, setIsEditModalOpen] = useState(false);
  const [isDeleteModalOpen, setIsDeleteModalOpen] = useState(false);
  const { category, folder } = rows[index];

  return (
    <div className={styles.row}>
      <div className={styles.category}>{category}</div>
      <div className={styles.folder} title={`/${folder}`}>
        <span className={styles.slash}>/</span>
        {folder}
      </div>

      <div className={styles.actions}>
        {isReadOnly ? null : (
          <IconButton
            name={icons.EDIT}
            aria-label={`Edit Category Folder, ${category}`}
            title="Edit Category Folder"
            onPress={() => setIsEditModalOpen(true)}
          />
        )}
      </div>

      <EditCategoryFolderModal
        isOpen={isEditModalOpen}
        rows={rows}
        index={index}
        onModalClose={() => setIsEditModalOpen(false)}
        onDeletePress={() => {
          setIsEditModalOpen(false);
          setIsDeleteModalOpen(true);
        }}
      />

      <ConfirmModal
        isOpen={isDeleteModalOpen}
        kind={kinds.DANGER}
        title="Delete Category Folder"
        message={
          <>
            {remove.error ? <Alert kind={kinds.DANGER}>Unable to delete the category folder: {remove.error.message}</Alert> : null}
            <p>
              Are you sure you want to delete the folder of &apos;{category}&apos;? Its downloads go into the Download
              Folder again; the folder and its files stay.
            </p>
          </>
        }
        confirmLabel={translate('Delete')}
        isSpinning={remove.isPending}
        onConfirm={() =>
          remove.mutate(
            { categoryFolders: rows.filter((_, i) => i !== index) },
            { onSuccess: () => setIsDeleteModalOpen(false) }
          )
        }
        onCancel={() => {
          remove.reset();
          setIsDeleteModalOpen(false);
        }}
      />
    </div>
  );
}

interface CategoryFoldersProps {
  rows: CategoryFolder[];
  // the variable that sets them instead of xg.config
  environment?: string;
  // Folder for Every Category, a row of the page's form
  children?: ReactNode;
}

function CategoryFolders({ rows, environment, children }: CategoryFoldersProps) {
  const [isAddModalOpen, setIsAddModalOpen] = useState(false);

  return (
    <FieldSet
      legend="Category Folders"
      caption="A folder below the Download Folder for the downloads of a category Sonarr, Radarr or Prowlarr sends"
    >
      {environment ? <FormInputHelpText text={`Set by ${environment} in the environment`} /> : null}

      <div className={styles.header}>
        <div className={styles.category}>Category</div>
        <div className={styles.folder}>{translate('Folder')}</div>
      </div>

      <div>
        {rows.map((row, index) => (
          // XG names them by their place only
          <CategoryFolderRow key={`${index}-${row.category}`} rows={rows} index={index} isReadOnly={!!environment} />
        ))}
      </div>

      {environment ? null : (
        <Link className={styles.addRow} onPress={() => setIsAddModalOpen(true)}>
          <Icon name={icons.ADD} size={12} />
          Add Category Folder
        </Link>
      )}

      <EditCategoryFolderModal isOpen={isAddModalOpen} rows={rows} onModalClose={() => setIsAddModalOpen(false)} />

      {children}
    </FieldSet>
  );
}

export default CategoryFolders;
