/* modified for XDCCGetarr on 2026-12-20: the options store of Helpers/Hooks/useOptionsStore (localStorage, xdccgetarr_advanced_settings) instead of zustand's createPersist. */
import { createOptionsStore } from 'Helpers/Hooks/useOptionsStore';

interface AdvancedSettingsState {
  showAdvancedSettings: boolean;
}

const advancedSettingsStore = createOptionsStore<AdvancedSettingsState>(
  'advanced_settings',
  () => ({ showAdvancedSettings: false })
);

export const useShowAdvancedSettings = () => {
  return advancedSettingsStore.useOptions().showAdvancedSettings;
};

export const toggleShowAdvancedSettings = () => {
  advancedSettingsStore.setOption(
    'showAdvancedSettings',
    !advancedSettingsStore.getOptions().showAdvancedSettings
  );
};
