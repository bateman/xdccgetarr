/* modified for XDCCGetarr on 2026-12-20: hasErrors keeps the save button disabled (SettingsSaveItems). */
import React, { type ReactNode } from 'react';
import PendingChangesModal from 'Components/Modal/PendingChangesModal';
import PageContent from 'Components/Page/PageContent';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import SettingsSaveItems from './SettingsSaveItems';
import useSettingsSave from './useSettingsSave';

interface SettingsPageProps {
  title: string;
  showSave?: boolean;
  isSaving?: boolean;
  hasPendingChanges?: boolean;
  hasErrors?: boolean;
  onSavePress?: () => void;
  toolbarChildren?: ReactNode;
  children?: ReactNode;
}

function SettingsPage({
  title,
  showSave = true,
  isSaving = false,
  hasPendingChanges = false,
  hasErrors = false,
  onSavePress,
  toolbarChildren,
  children,
}: SettingsPageProps) {
  const { pendingChangesModalProps } = useSettingsSave({
    hasPendingChanges,
    onSavePress,
  });

  return (
    <PageContent title={title}>
      <PageToolbar>
        <SettingsSaveItems
          showSave={showSave}
          isSaving={isSaving}
          hasPendingChanges={hasPendingChanges}
          hasErrors={hasErrors}
          onSavePress={onSavePress}
        />
        {toolbarChildren}
      </PageToolbar>

      <PendingChangesModal {...pendingChangesModalProps} />

      {children}
    </PageContent>
  );
}

export default SettingsPage;
