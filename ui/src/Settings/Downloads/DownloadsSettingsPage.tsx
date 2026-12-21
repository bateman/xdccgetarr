// Settings › Downloads: XG is the download client, so where Sonarr has its Download Clients page,
// XG has its own downloads: the folders with Sonarr's Minimum Free Space, a folder per category and passive DCC. In xg.config,
// saved with PUT /config, in effect at once but for the folders; a field an environment
// variable sets is read-only, as in Settings › General.
import React, { useCallback, useState } from 'react';
import { useConfig, useSaveConfig } from 'Api/hooks';
import { ConfigUpdate, XgConfig } from 'Api/types';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import CheckInput from 'Components/Form/CheckInput';
import formInputStyles from 'Components/Form/FormInput.module.css';
import TextInput from 'Components/Form/TextInput';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import Setting, { environmentOf } from '../Setting';
import SettingsPage from '../SettingsPage';
import styles from '../Settings.module.css';
import CategoryFolders from './CategoryFolders';

const TEXT_FIELDS = [
  'readyPath',
  'tempPath',
  'passiveDccPorts',
  'passiveDccAddress',
  'passiveDccPortsFile',
  'passiveDccAddressUrl',
] as const;

type TextField = (typeof TEXT_FIELDS)[number];
// typed as text, sent as a number
type Draft = Record<TextField | 'minimumFreeSpace', string> & { allCategoryFolders: boolean };

// Sonarr's lowest, in MB
const MINIMUM_FREE_SPACE = 100;

function draftOf(config: XgConfig): Draft {
  const draft = {
    allCategoryFolders: config.allCategoryFolders,
    minimumFreeSpace: String(config.minimumFreeSpace ?? MINIMUM_FREE_SPACE),
  } as Draft;

  TEXT_FIELDS.forEach((name) => (draft[name] = config[name] ?? ''));

  return draft;
}

// four dotted numbers of 0 to 255, as XG takes them (no 1234, 192.168.1 or 0x7f.0.0.1)
const isIPv4 = (value: string) =>
  /^(0|[1-9]\d{0,2})(\.(0|[1-9]\d{0,2})){3}$/.test(value) && value.split('.').every((part) => Number(part) <= 255);

// as XG checks them; XG's answer says more
const CHECKS: Partial<Record<TextField, (value: string) => string | undefined>> = {
  passiveDccPorts: (value) => (/^[\d\s,;:-]*$/.test(value) ? undefined : 'Ports like 50000-50004, or 50000:61234'),
  passiveDccAddress: (value) =>
    !value.trim() || isIPv4(value.trim()) ? undefined : 'An IPv4 address of four dotted numbers, or empty to look it up',
  passiveDccAddressUrl: (value) =>
    !value.trim() || /^https?:\/\/[^\s/@]+/i.test(value.trim()) ? undefined : 'An http or https URL',
};

function changesOf(config: XgConfig, draft: Draft) {
  const update: ConfigUpdate = {};
  const errors: Partial<Record<TextField | 'minimumFreeSpace', string>> = {};
  const fromEnvironment = (name: string) => environmentOf(config, name) !== undefined;

  TEXT_FIELDS.forEach((name) => {
    if (fromEnvironment(name) || draft[name] === (config[name] ?? '')) {
      return;
    }

    const error = CHECKS[name]?.(draft[name]);

    if (error) {
      errors[name] = error;
    } else {
      update[name] = draft[name];
    }
  });

  if (draft.minimumFreeSpace !== String(config.minimumFreeSpace ?? MINIMUM_FREE_SPACE)) {
    const value = Number(draft.minimumFreeSpace);

    if (!/^\d+$/.test(draft.minimumFreeSpace.trim()) || value < MINIMUM_FREE_SPACE || value > 2147483647) {
      errors.minimumFreeSpace = `A whole number from ${MINIMUM_FREE_SPACE} to 2147483647`;
    } else if (value !== config.minimumFreeSpace) {
      update.minimumFreeSpace = value;
    }
  }

  if (!fromEnvironment('allCategoryFolders') && draft.allCategoryFolders !== config.allCategoryFolders) {
    update.allCategoryFolders = draft.allCategoryFolders;
  }

  return { update, errors };
}

function DownloadsSettingsPage() {
  const { data: config, isFetching, isFetched, error } = useConfig();
  const save = useSaveConfig();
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

  const env = (name: string) => (config ? environmentOf(config, name) : undefined);

  const text = (name: TextField) => (
    <TextInput
      id={name}
      name={name}
      readOnly={!!env(name)}
      value={draft?.[name] ?? ''}
      hasError={!!errors[name]}
      onChange={change}
    />
  );

  // XG looks it up only while it has ports and no address of its own
  const detected = config?.passiveDccDetectedAddress;
  const detectedHelp = detected ? `. Detected: ${detected}` : config?.passiveDccAddress ? '' : '. Not detected yet';

  return (
    <SettingsPage
      title="Downloads Settings"
      hasPendingChanges={hasPendingChanges}
      hasErrors={hasErrors}
      isSaving={isPending}
      onSavePress={handleSavePress}
    >
      <PageContentBody>
        <div className={styles.section}>
          <PageHeading scope="Settings" title="Downloads" />

          {isFetching && !isFetched ? <LoadingIndicator /> : null}

          {!isFetching && error ? <Alert kind={kinds.DANGER}>Unable to load Downloads settings</Alert> : null}

          {save.error ? <Alert kind={kinds.DANGER}>Unable to save Downloads settings: {save.error.message}</Alert> : null}

          {config && draft && !error ? (
            <div id="downloadsSettings">
              <FieldSet legend="Folders" caption="Where XG keeps the downloads">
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
                  name="minimumFreeSpace"
                  label={translate('MinimumFreeSpace')}
                  help={translate('MinimumFreeSpaceHelpText')}
                  error={errors.minimumFreeSpace}
                >
                  {/* as Sonarr's FormInput with its unit */}
                  <div className={formInputStyles.inputContainer}>
                    <TextInput
                      id="minimumFreeSpace"
                      name="minimumFreeSpace"
                      type="number"
                      min={MINIMUM_FREE_SPACE}
                      value={draft.minimumFreeSpace}
                      hasError={!!errors.minimumFreeSpace}
                      onChange={change}
                    />
                    <div className={formInputStyles.inputUnitNumber}>MB</div>
                  </div>
                </Setting>
              </FieldSet>

              <CategoryFolders rows={config.categoryFolders ?? []} environment={env('categoryFolders')}>
                <Setting
                  name="allCategoryFolders"
                  label="Folder for Every Category"
                  help="A category without a row gets a folder named after it, e.g. prowlarr"
                >
                  <CheckInput
                    id="allCategoryFolders"
                    name="allCategoryFolders"
                    value={draft.allCategoryFolders}
                    isDisabled={!!env('allCategoryFolders')}
                    onChange={change}
                  />
                </Setting>
              </CategoryFolders>

              <FieldSet
                legend="Passive DCC"
                caption="For bots that only offer passive (reverse) DCC: XG listens on forwarded ports and the bot connects to it"
              >
                <Setting
                  name="passiveDccPorts"
                  label="Ports"
                  help="Forwarded to XG, e.g. 50000-50004, or 50000:61234 to announce another outside port; empty for no passive DCC"
                  error={errors.passiveDccPorts}
                  environment={env('passiveDccPorts')}
                >
                  {text('passiveDccPorts')}
                </Setting>
                <Setting
                  name="passiveDccAddress"
                  label="Public Address"
                  help={`The IPv4 address bots connect to; empty to look it up${detectedHelp}`}
                  error={errors.passiveDccAddress}
                  environment={env('passiveDccAddress')}
                >
                  {text('passiveDccAddress')}
                </Setting>
                <Setting
                  name="passiveDccPortsFile"
                  label="Ports File"
                  help="A file with the ports, read before every transfer instead of Ports, e.g. /gluetun/forwarded_port"
                  isAdvanced={true}
                  environment={env('passiveDccPortsFile')}
                >
                  {text('passiveDccPortsFile')}
                </Setting>
                <Setting
                  name="passiveDccAddressUrl"
                  label="Address Service"
                  help="An http or https URL that answers the public address as text; empty for api.ipify.org, checkip.amazonaws.com and icanhazip.com"
                  isAdvanced={true}
                  error={errors.passiveDccAddressUrl}
                  environment={env('passiveDccAddressUrl')}
                >
                  {text('passiveDccAddressUrl')}
                </Setting>
              </FieldSet>
            </div>
          ) : null}
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default DownloadsSettingsPage;
