import classNames from 'classnames';
import React, { ReactNode, useCallback, useState } from 'react';
import { ApiError } from 'Api/client';
import { useConfig, useSaveConfig } from 'Api/hooks';
import { ConfigUpdate, XgConfig } from 'Api/types';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import CheckInput from 'Components/Form/CheckInput';
import FormInputButton from 'Components/Form/FormInputButton';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import PasswordInput from 'Components/Form/PasswordInput';
import SelectInput, { SelectInputOption } from 'Components/Form/SelectInput';
import TextInput from 'Components/Form/TextInput';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { icons, kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import { AUTHENTICATION_REQUIRED, CERTIFICATE_VALIDATION, authenticationMethods } from './securityOptions';
import { useShowAdvancedSettings } from './advancedSettingsStore';
import ChangePasswordModal, { CredentialChange } from './ChangePasswordModal';
import FileHandlers from './FileHandlers';
import { allowedHostsError, networksError, normalizeAllowedHost, parseNetworks } from './networks';
import SettingsPage from './SettingsPage';
import formInputStyles from 'Components/Form/FormInput.module.css';
import styles from './Settings.module.css';

// The fields of the form. Left out on purpose: useWebserver (off, XG would start without
// this interface and without the API of Prowlarr, Sonarr and Radarr).
const TEXT_FIELDS = ['tempPath', 'readyPath', 'ircNick', 'ircRegisterEmail', 'bindAddress', 'urlBase', 'instanceName', 'backupFolder'] as const;
const NUMBER_FIELDS = {
  maxDownloadSpeedInKB: [0, 2147483647],
  maxDownloads: [0, 2147483647],
  webserverPort: [1, 65535],
  // days, Sonarr's ranges
  backupInterval: [1, 7],
  backupRetention: [1, 90],
  logSizeLimit: [1, 10],
} as const;
const CHECK_FIELDS = ['autoRegisterNickserv'] as const;
const SELECT_FIELDS = ['authenticationMethod', 'authenticationRequired', 'certificateValidation', 'logLevel'] as const;
// a list of networks, typed as one line
const LIST_FIELDS = ['trustedNetworks'] as const;
// names XG is opened under, typed as one line too
const ALLOWED_HOSTS_FIELD = 'allowedHosts';

// the variables that set a field instead of xg.config: the field is read-only here then, as in Sonarr
const ENVIRONMENT_VARIABLES: Record<string, string> = {
  authenticationMethod: 'XG__AUTH__METHOD',
  authenticationRequired: 'XG__AUTH__REQUIRED',
  trustedNetworks: 'XG__SERVER__TRUSTEDNETWORKS',
  allowedHosts: 'XG__SERVER__ALLOWEDHOSTS',
  logLevel: 'XG__LOG__LEVEL',
  username: 'XG__AUTH__USERNAME',
};

// the variable that sets a field, undefined when xg.config does
function environmentOf(config: XgConfig, name: string) {
  return config.fromEnvironment?.includes(name) ? ENVIRONMENT_VARIABLES[name] ?? name : undefined;
}

type TextField = (typeof TEXT_FIELDS)[number];
type NumberField = keyof typeof NUMBER_FIELDS;
type CheckField = (typeof CHECK_FIELDS)[number];
type SelectField = (typeof SELECT_FIELDS)[number];
type ListField = (typeof LIST_FIELDS)[number];

type Draft = Record<TextField | NumberField | SelectField | ListField | typeof ALLOWED_HOSTS_FIELD, string> &
  Record<CheckField, boolean> & { ircPassword: string };

// as Sonarr's LoggingSettings
const LOG_LEVELS: SelectInputOption[] = [
  { key: 'info', value: 'Info' },
  { key: 'debug', value: 'Debug' },
  { key: 'trace', value: 'Trace' },
];

function draftOf(config: XgConfig): Draft {
  const draft = { ircPassword: '' } as Draft;

  TEXT_FIELDS.forEach((name) => (draft[name] = config[name] ?? ''));
  (Object.keys(NUMBER_FIELDS) as NumberField[]).forEach((name) => (draft[name] = String(config[name])));
  CHECK_FIELDS.forEach((name) => (draft[name] = config[name]));
  SELECT_FIELDS.forEach((name) => (draft[name] = config[name] ?? ''));
  LIST_FIELDS.forEach((name) => (draft[name] = (config[name] ?? []).join(', ')));
  draft[ALLOWED_HOSTS_FIELD] = (config[ALLOWED_HOSTS_FIELD] ?? []).join(', ');

  return draft;
}

// What changed, as PUT /config takes it, and what is wrong with the draft
function changesOf(config: XgConfig, draft: Draft) {
  const update: ConfigUpdate = {};
  const errors: Partial<Record<keyof Draft, string>> = {};

  TEXT_FIELDS.forEach((name) => {
    if (draft[name] !== (config[name] ?? '')) {
      update[name] = draft[name];
    }
  });

  // only what changed is checked
  (Object.keys(NUMBER_FIELDS) as NumberField[]).forEach((name) => {
    const [min, max] = NUMBER_FIELDS[name];
    const value = Number(draft[name]);

    if (draft[name] === String(config[name])) {
      return;
    }

    if (!/^\d+$/.test(draft[name].trim()) || value < min || value > max) {
      errors[name] = `A whole number from ${min} to ${max}`;
    } else if (value !== config[name]) {
      update[name] = value;
    }
  });

  CHECK_FIELDS.forEach((name) => {
    if (draft[name] !== config[name]) {
      update[name] = draft[name];
    }
  });

  // what the environment sets is not XG's to save
  const fromEnvironment = (name: string) => environmentOf(config, name) !== undefined;

  if (!fromEnvironment('authenticationMethod') && draft.authenticationMethod !== (config.authenticationMethod ?? '')) {
    update.authenticationMethod = draft.authenticationMethod as XgConfig['authenticationMethod'];
  }

  if (!fromEnvironment('authenticationRequired') && draft.authenticationRequired !== (config.authenticationRequired ?? '')) {
    update.authenticationRequired = draft.authenticationRequired as XgConfig['authenticationRequired'];
  }

  if (draft.certificateValidation !== (config.certificateValidation ?? '')) {
    update.certificateValidation = draft.certificateValidation as XgConfig['certificateValidation'];
  }

  if (!fromEnvironment('logLevel') && draft.logLevel !== (config.logLevel ?? '')) {
    update.logLevel = draft.logLevel as XgConfig['logLevel'];
  }

  LIST_FIELDS.forEach((name) => {
    const networks = parseNetworks(draft[name]);

    if (fromEnvironment(name) || networks.join(',') === (config[name] ?? []).join(',')) {
      return;
    }

    const error = networksError(networks);

    if (error) {
      errors[name] = error;
    } else {
      update[name] = networks;
    }
  });

  const hosts = parseNetworks(draft[ALLOWED_HOSTS_FIELD]).map(normalizeAllowedHost);

  if (!fromEnvironment(ALLOWED_HOSTS_FIELD) && hosts.join(',') !== (config[ALLOWED_HOSTS_FIELD] ?? []).join(',')) {
    const error = allowedHostsError(hosts);

    if (error) {
      errors[ALLOWED_HOSTS_FIELD] = error;
    } else {
      update[ALLOWED_HOSTS_FIELD] = hosts;
    }
  }

  // the nick goes into IRC commands, as XG checks it too
  if (update.ircNick !== undefined && (!draft.ircNick.trim() || /\s/.test(draft.ircNick))) {
    errors.ircNick = 'Required, without spaces';
  }

  if (draft.ircPassword) {
    update.ircPassword = draft.ircPassword;
  }

  return { update, errors };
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

function GeneralSettingsPage() {
  const { data: config, isFetching, isFetched, error } = useConfig();
  const save = useSaveConfig();
  // what was typed, over the settings as XG has them (Sonarr's pending changes)
  const [edits, setEdits] = useState<Partial<Draft>>({});
  const [credentialChange, setCredentialChange] = useState<CredentialChange | null>(null);

  // the consequences XG wants confirmed before it saves a security change
  const [confirmChanges, setConfirmChanges] = useState<string[] | null>(null);

  const draft = config ? { ...draftOf(config), ...edits } : null;
  const { update, errors } = config && draft ? changesOf(config, draft) : { update: {}, errors: {} };
  const hasErrors = Object.keys(errors).length > 0;
  const hasPendingChanges = Object.keys(update).length > 0 || hasErrors;
  const { mutate, reset, isError, isPending } = save;

  const change = useCallback(
    ({ name, value }: { name: string; value: string | boolean }) => {
      // only an old error: a reset would detach the save still running from this page
      if (isError) {
        reset();
      }
      setEdits((current) => ({ ...current, [name]: value }));
    },
    [isError, reset]
  );

  const saveUpdate = useCallback(
    (changes: ConfigUpdate) =>
      mutate(changes, {
        onSuccess: () => {
          setEdits({});
          setConfirmChanges(null);
        },
        onError: (saveError) => {
          // what could lock this browser out, or lets more in: one modal that lists it
          const body = saveError instanceof ApiError ? saveError.body : undefined;

          if (body?.confirmationRequired && Array.isArray(body.changes)) {
            setConfirmChanges(body.changes.map(String));
          }
        },
      }),
    [mutate]
  );

  const handleSavePress = useCallback(() => {
    // Ctrl/Cmd+S too: one save at a time
    if (!isPending && !hasErrors && Object.keys(update).length > 0) {
      saveUpdate(update);
    }
  }, [isPending, hasErrors, update, saveUpdate]);

  const handleConfirmSave = useCallback(() => {
    if (!isPending) {
      saveUpdate({ ...update, confirm: true });
    }
  }, [isPending, update, saveUpdate]);

  const handleConfirmCancel = useCallback(() => {
    setConfirmChanges(null);
    reset();
  }, [reset]);

  const isConfirmError = save.error instanceof ApiError && !!save.error.body?.confirmationRequired;

  const env = (name: string) => (config ? environmentOf(config, name) : undefined);

  const text = (
    name: TextField | NumberField | ListField | typeof ALLOWED_HOSTS_FIELD,
    type: 'text' | 'number' = 'text'
  ) => (
    <TextInput
      id={name}
      name={name}
      type={type}
      readOnly={!!env(name)}
      value={draft?.[name] ?? ''}
      hasError={!!errors[name]}
      onChange={change}
    />
  );

  const select = (name: SelectField, values: SelectInputOption[], hasWarning = false) => (
    <SelectInput
      id={name}
      name={name}
      value={draft?.[name] ?? ''}
      values={values}
      isDisabled={!!env(name)}
      hasWarning={hasWarning}
      onChange={change}
    />
  );

  const isExternal = draft?.authenticationMethod === 'external';
  const isCertificateValidationDisabled = draft?.certificateValidation === 'disabled';

  return (
    <SettingsPage
      title={translate('GeneralSettings')}
      hasPendingChanges={hasPendingChanges}
      hasErrors={hasErrors}
      isSaving={save.isPending}
      onSavePress={handleSavePress}
    >
      <PageContentBody>
        <div className={styles.section}>
          <PageHeading scope="Settings" title="General" />

          {isFetching && !isFetched ? <LoadingIndicator /> : null}

          {!isFetching && error ? (
            <Alert kind={kinds.DANGER}>{translate('GeneralSettingsLoadError')}</Alert>
          ) : null}

          {save.error && !isConfirmError ? (
            <Alert kind={kinds.DANGER}>Unable to save General settings: {save.error.message}</Alert>
          ) : null}

          {config && draft && !error ? (
            <div id="generalSettings">
              <FieldSet legend="Downloads" caption="Where XG keeps the downloads, and how many it fetches at once">
                <Setting
                  name="readyPath"
                  label="Download Folder"
                  help="Where finished files go, for Sonarr and Radarr to import"
                  requiresRestart={true}
                >
                  {text('readyPath')}
                </Setting>
                <Setting
                  name="tempPath"
                  label="Temporary Folder"
                  help="Where the parts of the downloads are until they are complete"
                  requiresRestart={true}
                  isAdvanced={true}
                >
                  {text('tempPath')}
                </Setting>
                <Setting
                  name="maxDownloadSpeedInKB"
                  label="Speed Limit"
                  help="Of each download, in kB/s; 0 for none"
                  error={errors.maxDownloadSpeedInKB}
                >
                  {text('maxDownloadSpeedInKB', 'number')}
                </Setting>
                <Setting
                  name="maxDownloads"
                  label="Maximum Downloads"
                  help="Downloads at once; 0 for no limit"
                  error={errors.maxDownloads}
                >
                  {text('maxDownloads', 'number')}
                </Setting>
              </FieldSet>

              <FieldSet legend="IRC" caption="The nick XG uses on every network, and its NickServ registration">
                <Setting name="ircNick" label="Nick" help="XG's nick on every network" error={errors.ircNick}>
                  {text('ircNick')}
                </Setting>
                <Setting
                  name="ircPassword"
                  label="NickServ Password"
                  help={
                    config.ircPasswordSet
                      ? 'Set; leave it empty to keep it'
                      : 'Not set; networks that ask for one refuse the nick'
                  }
                >
                  <PasswordInput
                    id="ircPassword"
                    name="ircPassword"
                    type="password"
                    value={draft.ircPassword}
                    placeholder={config.ircPasswordSet ? 'Set' : 'Not set'}
                    onChange={change}
                  />
                </Setting>
                <Setting name="ircRegisterEmail" label="NickServ Email" help="For registering the nick" isAdvanced={true}>
                  {text('ircRegisterEmail')}
                </Setting>
                <Setting
                  name="autoRegisterNickserv"
                  label="Register Nick"
                  help="When NickServ asks, with the password and email above"
                  isAdvanced={true}
                >
                  <CheckInput
                    id="autoRegisterNickserv"
                    name="autoRegisterNickserv"
                    value={draft.autoRegisterNickserv}
                    onChange={change}
                  />
                </Setting>
              </FieldSet>

              <FieldSet
                legend={translate('Host')}
                caption="Where XG listens and what it calls itself; saved now, used after a restart, but for Allowed Hosts"
              >
                <Setting
                  name="bindAddress"
                  label={translate('BindAddress')}
                  help={translate('BindAddressHelpText')}
                  requiresRestart={true}
                  isAdvanced={true}
                >
                  {text('bindAddress')}
                </Setting>
                <Setting
                  name="webserverPort"
                  label={translate('PortNumber')}
                  help="The port the container publishes must change with it"
                  requiresRestart={true}
                  error={errors.webserverPort}
                >
                  {text('webserverPort', 'number')}
                </Setting>
                <Setting
                  name="urlBase"
                  label={translate('UrlBase')}
                  help={`${translate('UrlBaseHelpText')}, like /xg: the interface and every API move below it`}
                  requiresRestart={true}
                  isAdvanced={true}
                >
                  {text('urlBase')}
                </Setting>
                <Setting
                  name="instanceName"
                  label={translate('InstanceName')}
                  help="Instance name in the tab and the header"
                  requiresRestart={true}
                  isAdvanced={true}
                >
                  {text('instanceName')}
                </Setting>
                <Setting
                  name="allowedHosts"
                  label={translate('AllowedHosts')}
                  help={translate('AllowedHostsHelpText')}
                  error={errors.allowedHosts}
                  environment={env('allowedHosts')}
                >
                  {text('allowedHosts')}
                </Setting>
              </FieldSet>

              <FieldSet
                legend={translate('Security')}
                caption="Who needs the password; in effect as soon as it is saved"
                notice={
                  config.clientAddress ? (
                    <Alert kind={kinds.INFO}>
                      XG sees this browser as <strong>{config.clientAddress}</strong>
                      {config.proxyAddress ? <> through the proxy <strong>{config.proxyAddress}</strong></> : null}.
                      A change that would lock it out asks first.
                    </Alert>
                  ) : null
                }
              >
                <Setting
                  name="authenticationMethod"
                  label={translate('Authentication')}
                  help={translate('AuthenticationMethodHelpText')}
                  environment={env('authenticationMethod')}
                  warning={
                    isExternal
                      ? 'XG asks for no password at all: only for a reverse proxy in front of it that does the login, with XG reachable through that proxy only'
                      : undefined
                  }
                >
                  {select('authenticationMethod', authenticationMethods(config), isExternal)}
                </Setting>
                {isExternal ? null : (
                  <Setting
                    name="authenticationRequired"
                    label={translate('AuthenticationRequired')}
                    help={translate('AuthenticationRequiredHelpText')}
                    environment={env('authenticationRequired')}
                  >
                    {select('authenticationRequired', AUTHENTICATION_REQUIRED)}
                  </Setting>
                )}
                <Setting
                  name="username"
                  label={translate('Username')}
                  help="Changed with the current password, at once: every other browser will have to log in again"
                  environment={env('username')}
                >
                  <div className={formInputStyles.inputGroupContainer}>
                    <div className={classNames(formInputStyles.inputGroup, !env('username') && formInputStyles.hasButtons)}>
                      <div className={formInputStyles.inputContainer}>
                        <TextInput
                          id="username"
                          name="username"
                          value={config.username ?? ''}
                          readOnly={true}
                          hasButton={!env('username')}
                          onChange={() => undefined}
                        />
                      </div>
                      {env('username') ? null : (
                        <FormInputButton
                          kind={kinds.DEFAULT}
                          title="Change Username"
                          aria-label="Change Username"
                          onPress={() => setCredentialChange('username')}
                        >
                          <Icon name={icons.EDIT} />
                        </FormInputButton>
                      )}
                    </div>
                  </div>
                </Setting>
                <Setting
                  name="changePassword"
                  label="Password"
                  help="Changed at once: every other browser will have to log in again"
                >
                  {/* named by its text: the row's label would name it "Password" */}
                  <Button onPress={() => setCredentialChange('password')}>
                    Change Password
                  </Button>
                </Setting>
                <Setting
                  name="certificateValidation"
                  label={translate('CertificateValidation')}
                  help={translate('CertificateValidationHelpText')}
                  warning={
                    isCertificateValidationDisabled
                      ? 'No certificate is checked: anyone between XG and xdcc.eu, an IRC server, the IP lookup or a webhook can read and change what XG sends'
                      : undefined
                  }
                >
                  {select('certificateValidation', CERTIFICATE_VALIDATION, isCertificateValidationDisabled)}
                </Setting>
                <Setting
                  name="trustedNetworks"
                  label={translate('TrustedNetworks')}
                  help={translate('TrustedNetworksHelpText')}
                  error={errors.trustedNetworks}
                  environment={env('trustedNetworks')}
                >
                  {text('trustedNetworks')}
                </Setting>
              </FieldSet>

              <FieldSet legend="Logging" caption="Configure the logging level and log retention">
                <Setting
                  name="logLevel"
                  label="Log Level"
                  help="The log files of System › Log Files: xg.txt always, xg.debug.txt and xg.trace.txt at these levels. In effect at once"
                  warning={draft?.logLevel === 'trace' ? 'Trace logging should only be enabled temporarily' : undefined}
                  environment={env('logLevel')}
                >
                  {select('logLevel', LOG_LEVELS)}
                </Setting>
                <Setting
                  name="logSizeLimit"
                  label="Log Size Limit"
                  help="Maximum log file size in MB before archiving. Default is 1MB."
                  isAdvanced={true}
                  error={errors.logSizeLimit}
                >
                  {text('logSizeLimit', 'number')}
                </Setting>
              </FieldSet>

              <FieldSet legend={translate('Backups')} caption={translate('BackupsCaption')}>
                <Setting
                  name="backupFolder"
                  label={translate('Folder')}
                  help={translate('BackupFolderHelpText')}
                  isAdvanced={true}
                  error={errors.backupFolder}
                >
                  {text('backupFolder')}
                </Setting>
                <Setting
                  name="backupInterval"
                  label={translate('Interval')}
                  help={`${translate('BackupIntervalHelpText')}, in days`}
                  isAdvanced={true}
                  error={errors.backupInterval}
                >
                  {text('backupInterval', 'number')}
                </Setting>
                <Setting
                  name="backupRetention"
                  label={translate('Retention')}
                  help={`${translate('BackupRetentionHelpText')}, in days`}
                  isAdvanced={true}
                  error={errors.backupRetention}
                >
                  {text('backupRetention', 'number')}
                </Setting>
              </FieldSet>

              <FileHandlers handlers={config.fileHandlers ?? []} />

              <ChangePasswordModal
                what={credentialChange}
                username={config.username ?? ''}
                onModalClose={() => setCredentialChange(null)}
              />

              <ConfirmModal
                isOpen={confirmChanges !== null}
                kind={kinds.DANGER}
                title="Confirm Security Changes"
                message={
                  <>
                    <p>Saving these settings will:</p>
                    <ul>
                      {(confirmChanges ?? []).map((line) => (
                        <li key={line}>{line}</li>
                      ))}
                    </ul>
                  </>
                }
                confirmLabel="Save Anyway"
                isSpinning={isPending}
                onConfirm={handleConfirmSave}
                onCancel={handleConfirmCancel}
              />
            </div>
          ) : null}
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default GeneralSettingsPage;
