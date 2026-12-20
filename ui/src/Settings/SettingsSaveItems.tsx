/* modified for XDCCGetarr on 2026-12-20: the save button stays disabled while a field has an error (XG checks the fields in the browser). */
import React from 'react';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import { icons } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import AdvancedSettingsButton from './AdvancedSettingsButton';

interface SettingsSaveItemsProps {
  showSave?: boolean;
  isSaving?: boolean;
  hasPendingChanges?: boolean;
  hasErrors?: boolean;
  onSavePress?: () => void;
}

function SettingsSaveItems({
  showSave = true,
  isSaving = false,
  hasPendingChanges = false,
  hasErrors = false,
  onSavePress,
}: SettingsSaveItemsProps) {
  return (
    <>
      <ToolbarItem id="advanced-settings" pinned={true}>
        <AdvancedSettingsButton showLabel={true} />
      </ToolbarItem>

      {showSave ? (
        <ToolbarItem
          id="save"
          priority={1}
          groupId="save"
          label={
            hasPendingChanges
              ? translate('SaveChanges')
              : translate('NoChanges')
          }
          iconName={icons.SAVE}
          isSpinning={isSaving}
          isDisabled={!hasPendingChanges || hasErrors}
          onPress={onSavePress}
        />
      ) : null}
    </>
  );
}

export default SettingsSaveItems;
