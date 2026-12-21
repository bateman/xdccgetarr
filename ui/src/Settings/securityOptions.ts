// Sonarr's option lists of Settings › General › Security (its SecuritySettings.tsx), shared
// by the settings page and the first-start Authentication Required modal
import { XgConfig } from 'Api/types';
import { SelectInputOption } from 'Components/Form/SelectInput';
import translate from 'Utilities/String/translate';

// Sonarr's options: Forms only; Basic and External are set in xg.config or the environment and
// shown, not chosen, while they are in effect
export function authenticationMethods(config: XgConfig): SelectInputOption[] {
  return [
    { key: 'forms', value: () => translate('AuthForm') },
    ...(config.authenticationMethod === 'basic' ? [{ key: 'basic', value: () => translate('AuthBasic'), disabled: true }] : []),
    ...(config.authenticationMethod === 'external' ? [{ key: 'external', value: () => translate('External'), disabled: true }] : []),
  ];
}

export const AUTHENTICATION_REQUIRED: SelectInputOption[] = [
  { key: 'enabled', value: () => translate('Enabled') },
  { key: 'disabledForLocalAddresses', value: () => translate('DisabledForLocalAddresses') },
  { key: 'disabledForLocalhost', value: () => translate('DisabledForLocalhost') },
];

export const CERTIFICATE_VALIDATION: SelectInputOption[] = [
  { key: 'enabled', value: () => translate('Enabled') },
  { key: 'disabledForLocalAddresses', value: () => translate('DisabledForLocalAddresses') },
  { key: 'disabled', value: () => translate('Disabled') },
];
