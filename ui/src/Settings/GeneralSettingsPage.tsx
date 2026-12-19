import React, { FormEvent, ReactNode, useEffect, useState } from 'react';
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
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import { kinds } from 'Helpers/Props';
import styles from './Settings.module.css';

const RESTART = 'XG uses it after a restart.';

// The fields of the form. Left out on purpose: the Jabber settings (this build of XG
// never starts its Jabber plugin) and useWebserver (off, XG would start without this
// interface and without the API of Prowlarr, Sonarr and Radarr).
const TEXT_FIELDS = ['tempPath', 'readyPath', 'ircNick', 'ircRegisterEmail', 'elasticSearchHost'] as const;
const NUMBER_FIELDS = {
  maxDownloadSpeedInKB: [0, 2147483647],
  maxDownloads: [0, 2147483647],
  webserverPort: [1, 65535],
  elasticSearchPort: [1, 65535],
} as const;
const CHECK_FIELDS = ['autoRegisterNickserv', 'useElasticSearch'] as const;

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

  // only what changed is checked: XG keeps a port 0 for Elasticsearch until it is used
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
  warning?: string;
  error?: string;
  children: ReactNode;
}

function Setting({ name, label, help, warning, error, children }: SettingProps) {
  return (
    <FormRow>
      <FormLabel name={name} hasError={!!error}>
        {label}
      </FormLabel>
      <FormInputHelpText text={help} />
      <FormInputHelpText text={warning} isWarning={true} />
      <FormInputHelpText text={error} isError={true} />
      <div>{children}</div>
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
      legend="File handlers"
      caption={
        <>
          They run commands on every finished file whose name matches. Change them in{' '}
          <a href="/">the old interface</a>.
        </>
      }
    >
      {handlers.length === 0 ? <div className={styles.muted}>None.</div> : null}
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

function ConfigForm({ config }: { config: XgConfig }) {
  const [draft, setDraft] = useState(() => draftOf(config));
  // a fresh config (after a save, or changed in the old interface) replaces the draft: never save old values back
  useEffect(() => setDraft(draftOf(config)), [config]);
  const save = useSaveConfig();
  const { update, errors } = changesOf(config, draft);
  const hasChanges = Object.keys(update).length > 0;
  const hasErrors = Object.keys(errors).length > 0;

  const change = ({ name, value }: { name: string; value: string | boolean }) => {
    save.reset();
    setDraft((d) => ({ ...d, [name]: value }));
  };

  const text = (name: TextField | NumberField, type: 'text' | 'number' = 'text') => (
    <TextInput
      id={name}
      name={name}
      type={type}
      value={draft[name]}
      hasError={!!errors[name]}
      onChange={change}
    />
  );

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault();

    if (hasChanges && !hasErrors) {
      save.mutate(update);
    }
  };

  return (
    <form onSubmit={handleSubmit} noValidate={true}>
      <FieldSet legend="Downloads">
        <Setting name="tempPath" label="Temporary folder" help={`Where the parts of the downloads are. ${RESTART}`}>
          {text('tempPath')}
        </Setting>
        <Setting
          name="readyPath"
          label="Download folder"
          help={`Where finished files go, for Sonarr and Radarr to import. ${RESTART}`}
        >
          {text('readyPath')}
        </Setting>
        <Setting
          name="maxDownloadSpeedInKB"
          label="Speed limit"
          help="Of each download, in kB/s; 0 for none."
          error={errors.maxDownloadSpeedInKB}
        >
          {text('maxDownloadSpeedInKB', 'number')}
        </Setting>
        <Setting name="maxDownloads" label="Downloads at once" help="0 for no limit." error={errors.maxDownloads}>
          {text('maxDownloads', 'number')}
        </Setting>
      </FieldSet>

      <FieldSet legend="IRC">
        <Setting name="ircNick" label="Nick" help="XG's nick on every network." error={errors.ircNick}>
          {text('ircNick')}
        </Setting>
        <Setting
          name="ircPassword"
          label="NickServ password"
          help={
            config.ircPasswordSet
              ? 'Set. Leave it empty to keep it.'
              : 'Not set. Networks that ask for one refuse the nick.'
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
        <Setting name="ircRegisterEmail" label="NickServ email" help="For registering the nick.">
          {text('ircRegisterEmail')}
        </Setting>
        <Setting name="autoRegisterNickserv" label="Register the nick" help="When NickServ asks, with the password and email above.">
          <CheckInput
            id="autoRegisterNickserv"
            name="autoRegisterNickserv"
            value={draft.autoRegisterNickserv}
            onChange={change}
          />
        </Setting>
      </FieldSet>

      <FieldSet
        legend="Web server"
        caption="The password of the web interface is changed in the old interface."
      >
        <Setting
          name="webserverPort"
          label="Port"
          help={RESTART}
          warning="The port the container publishes must change with it."
          error={errors.webserverPort}
        >
          {text('webserverPort', 'number')}
        </Setting>
      </FieldSet>

      <FieldSet legend="Elasticsearch">
        <Setting name="useElasticSearch" label="Use Elasticsearch" help={RESTART}>
          <CheckInput
            id="useElasticSearch"
            name="useElasticSearch"
            value={draft.useElasticSearch}
            onChange={change}
          />
        </Setting>
        <Setting name="elasticSearchHost" label="Host">{text('elasticSearchHost')}</Setting>
        <Setting name="elasticSearchPort" label="Port" error={errors.elasticSearchPort}>
          {text('elasticSearchPort', 'number')}
        </Setting>
      </FieldSet>

      <FileHandlers handlers={config.fileHandlers ?? []} />

      {save.error ? <Alert kind={kinds.DANGER}>Could not save the settings: {save.error.message}</Alert> : null}
      {save.isSuccess ? <Alert kind={kinds.SUCCESS}>Saved.</Alert> : null}
      <div className={styles.buttons}>
        <Button kind={kinds.PRIMARY} type="submit" isDisabled={!hasChanges || hasErrors || save.isPending}>
          Save
        </Button>
        <Button isDisabled={(!hasChanges && !hasErrors) || save.isPending} onPress={() => setDraft(draftOf(config))}>
          Undo the changes
        </Button>
      </div>
    </form>
  );
}

function GeneralSettingsPage() {
  const { data, isLoading, error } = useConfig();

  return (
    <PageContent title="General Settings">
      <PageContentBody>
        {isLoading ? <LoadingIndicator /> : null}
        {error ? <Alert kind={kinds.DANGER}>Could not load the settings: {error.message}</Alert> : null}
        {data ? <ConfigForm config={data} /> : null}
      </PageContentBody>
    </PageContent>
  );
}

export default GeneralSettingsPage;
