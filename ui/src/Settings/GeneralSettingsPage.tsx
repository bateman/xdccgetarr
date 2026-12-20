import React, { ReactNode, useCallback, useState } from 'react';
import { useConfig, useSaveConfig } from 'Api/hooks';
import { ConfigUpdate, FileHandler, FileHandlerProcess, XgConfig } from 'Api/types';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import CheckInput from 'Components/Form/CheckInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import PasswordInput from 'Components/Form/PasswordInput';
import TextInput from 'Components/Form/TextInput';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import { useShowAdvancedSettings } from './advancedSettingsStore';
import SettingsPage from './SettingsPage';
import styles from './Settings.module.css';

// The fields of the form. Left out on purpose: useWebserver (off, XG would start without
// this interface and without the API of Prowlarr, Sonarr and Radarr).
const TEXT_FIELDS = ['tempPath', 'readyPath', 'ircNick', 'ircRegisterEmail'] as const;
const NUMBER_FIELDS = {
  maxDownloadSpeedInKB: [0, 2147483647],
  maxDownloads: [0, 2147483647],
  webserverPort: [1, 65535],
} as const;
const CHECK_FIELDS = ['autoRegisterNickserv'] as const;

type TextField = (typeof TEXT_FIELDS)[number];
type NumberField = keyof typeof NUMBER_FIELDS;
type CheckField = (typeof CHECK_FIELDS)[number];

type Draft = Record<TextField | NumberField, string> &
  Record<CheckField, boolean> & { ircPassword: string };

function draftOf(config: XgConfig): Draft {
  const draft = { ircPassword: '' } as Draft;

  TEXT_FIELDS.forEach((name) => (draft[name] = config[name] ?? ''));
  (Object.keys(NUMBER_FIELDS) as NumberField[]).forEach((name) => (draft[name] = String(config[name])));
  CHECK_FIELDS.forEach((name) => (draft[name] = config[name]));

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
  error?: string;
  children: ReactNode;
}

// A row as Sonarr's: label, help and warning on the left; the input, and its error under it, on the right.
// An advanced row with an error stays: the error keeps Save disabled.
function Setting({ name, label, help, requiresRestart, isAdvanced, error, children }: SettingProps) {
  const showAdvancedSettings = useShowAdvancedSettings();

  return (
    <FormRow advancedSettings={showAdvancedSettings || !!error} isAdvanced={isAdvanced}>
      <FormLabel name={name} hasError={!!error}>
        {label}
      </FormLabel>
      <FormInputHelpText text={help} />
      {requiresRestart ? (
        <FormInputHelpText text={translate('RestartRequiredHelpTextWarning')} isWarning={true} />
      ) : null}
      <div>
        {children}
        <FormInputHelpText text={error} isError={true} />
      </div>
    </FormRow>
  );
}

// The processes of a handler, a list linked by next
function processesOf(handler: FileHandler) {
  const processes: FileHandlerProcess[] = [];

  // at most 20: a list that loops would never end
  for (let step = handler.process; step && processes.length < 20; step = step.next) {
    processes.push(step);
  }

  return processes;
}

function FileHandlers({ handlers }: { handlers: FileHandler[] }) {
  return (
    <FieldSet
      legend="File Handlers"
      caption={
        <>
          Commands XG runs on every finished file whose name matches, changed in{' '}
          <a href="/">the old interface</a>
        </>
      }
    >
      {handlers.length === 0 ? <div className={styles.muted}>None</div> : null}
      {handlers.map((handler, index) => (
        <div key={index} className={styles.handler}>
          <div>
            <span className={styles.muted}>Name matches </span>
            <code className={styles.code}>{handler.regex}</code>
          </div>
          <ol className={styles.processes}>
            {processesOf(handler).map((process, step) => (
              <li key={step}>
                <code className={styles.code}>
                  {process.command} {process.arguments}
                </code>
              </li>
            ))}
          </ol>
        </div>
      ))}
    </FieldSet>
  );
}

function GeneralSettingsPage() {
  const { data: config, isFetching, isFetched, error } = useConfig();
  const save = useSaveConfig();
  const showAdvancedSettings = useShowAdvancedSettings();
  // what was typed, over the settings as XG has them (Sonarr's pending changes)
  const [edits, setEdits] = useState<Partial<Draft>>({});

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

  const handleSavePress = useCallback(() => {
    // Ctrl/Cmd+S too: one save at a time
    if (!isPending && !hasErrors && Object.keys(update).length > 0) {
      mutate(update, { onSuccess: () => setEdits({}) });
    }
  }, [isPending, hasErrors, update, mutate]);

  const text = (name: TextField | NumberField, type: 'text' | 'number' = 'text') => (
    <TextInput
      id={name}
      name={name}
      type={type}
      value={draft?.[name] ?? ''}
      hasError={!!errors[name]}
      onChange={change}
    />
  );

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

          {save.error ? (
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

              {/* only an advanced row: the section goes with it, as Sonarr's Updates */}
              {showAdvancedSettings || errors.webserverPort ? (
                <FieldSet
                  legend="Web Server"
                  caption="The port of this interface and of the API; the password is changed in the old interface"
                >
                  <Setting
                    name="webserverPort"
                    label="Port Number"
                    help="The port the container publishes must change with it"
                    requiresRestart={true}
                    isAdvanced={true}
                    error={errors.webserverPort}
                  >
                    {text('webserverPort', 'number')}
                  </Setting>
                </FieldSet>
              ) : null}

              <FileHandlers handlers={config.fileHandlers ?? []} />
            </div>
          ) : null}
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default GeneralSettingsPage;
