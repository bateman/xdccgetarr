import React, { ReactNode } from 'react';
import { XgConfig } from 'Api/types';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import translate from 'Utilities/String/translate';
import { useShowAdvancedSettings } from './advancedSettingsStore';

// the variables that set a field instead of xg.config: the field is read-only here then, as in Sonarr
const ENVIRONMENT_VARIABLES: Record<string, string> = {
  authenticationMethod: 'XG__AUTH__METHOD',
  authenticationRequired: 'XG__AUTH__REQUIRED',
  trustedNetworks: 'XG__SERVER__TRUSTEDNETWORKS',
  allowedHosts: 'XG__SERVER__ALLOWEDHOSTS',
  logLevel: 'XG__LOG__LEVEL',
  username: 'XG__AUTH__USERNAME',
  categoryFolders: 'XG_CATEGORY_FOLDERS',
  allCategoryFolders: 'XG_CATEGORY_FOLDERS',
  passiveDccPorts: 'XG_PASSIVE_DCC_PORTS',
  passiveDccPortsFile: 'XG_PASSIVE_DCC_PORTS_FILE',
  passiveDccAddress: 'XG_PASSIVE_DCC_IP',
  passiveDccAddressUrl: 'XG_PASSIVE_DCC_IP_URL',
};

// the variable that sets a field, undefined when xg.config does
export function environmentOf(config: XgConfig, name: string) {
  return config.fromEnvironment?.includes(name) ? ENVIRONMENT_VARIABLES[name] ?? name : undefined;
}

interface SettingProps {
  // the name of its input, for the label
  name: string;
  label: string;
  help?: string;
  requiresRestart?: boolean;
  isAdvanced?: boolean;
  warning?: string;
  error?: string;
  // the variable that sets it instead of xg.config
  environment?: string;
  children: ReactNode;
}

// A row as Sonarr's: label, help and warning on the left; the input, and its error under it, on the right.
// An advanced row with an error stays: the error keeps Save disabled.
function Setting({ name, label, help, requiresRestart, isAdvanced, warning, error, environment, children }: SettingProps) {
  const showAdvancedSettings = useShowAdvancedSettings();

  return (
    <FormRow advancedSettings={showAdvancedSettings || !!error} isAdvanced={isAdvanced}>
      <FormLabel name={name} hasError={!!error}>
        {label}
      </FormLabel>
      <FormInputHelpText text={help} />
      {environment ? <FormInputHelpText text={`Set by ${environment} in the environment`} /> : null}
      {requiresRestart ? (
        <FormInputHelpText text={translate('RestartRequiredHelpTextWarning')} isWarning={true} />
      ) : null}
      <FormInputHelpText text={warning} isWarning={true} />
      <div>
        {children}
        <FormInputHelpText text={error} isError={true} />
      </div>
    </FormRow>
  );
}

export default Setting;
