import React, { FormEvent, useRef, useState } from 'react';
import { useAddApiKey, useApiKeys, useDeleteApiKey, useSetApiKeyEnabled } from 'Api/hooks';
import { ApiKey } from 'Api/types';
import Alert from 'Components/Alert';
import Button from 'Components/Link/Button';
import IconButton from 'Components/Link/IconButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import styles from './Settings.module.css';

const columns: Column[] = [
  { name: 'name', label: 'Name', isVisible: true },
  { name: 'key', label: 'API key', isVisible: true },
  { name: 'successCount', label: 'Successes', isVisible: true },
  { name: 'errorCount', label: 'Errors', isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

// The clipboard API needs https or localhost; XG on the LAN is plain http, where
// copying the selected text still works
async function copyText(text: string, element: HTMLElement | null) {
  if (navigator.clipboard && window.isSecureContext) {
    await navigator.clipboard.writeText(text);
    return true;
  }

  if (!element) {
    return false;
  }

  const range = document.createRange();
  range.selectNodeContents(element);
  window.getSelection()?.removeAllRanges();
  window.getSelection()?.addRange(range);

  return document.execCommand('copy');
}

function KeyCell({ apiKey }: { apiKey: ApiKey }) {
  const codeRef = useRef<HTMLElement>(null);
  const [copied, setCopied] = useState(false);

  const handleCopy = () =>
    copyText(apiKey.key, codeRef.current)
      .then((done) => {
        setCopied(done);
        window.setTimeout(() => setCopied(false), 2000);
      })
      .catch(() => setCopied(false));

  return (
    <span className={styles.key}>
      <code ref={codeRef} className={styles.code}>
        {apiKey.key}
      </code>
      <IconButton
        name={copied ? icons.CHECK : icons.CLIPBOARD}
        title={copied ? 'Copied' : 'Copy the key'}
        onPress={handleCopy}
      />
    </span>
  );
}

function ApiKeysPage() {
  const { data, isLoading, error } = useApiKeys();
  const add = useAddApiKey();
  const setEnabled = useSetApiKeyEnabled();
  const remove = useDeleteApiKey();
  const [name, setName] = useState('');
  const [toDelete, setToDelete] = useState<ApiKey | null>(null);

  const handleAdd = (event: FormEvent) => {
    event.preventDefault();

    if (name.trim()) {
      add.mutate(name.trim(), { onSuccess: () => setName('') });
    }
  };

  const changeError = add.error ?? setEnabled.error ?? remove.error;

  return (
    <PageContent title="API Keys">
      <PageContentBody>
        <PageHeading scope="Settings" title="API Keys" />

        <div className={styles.hint}>
          Prowlarr, Sonarr and Radarr log in to XG with a key. A new key starts disabled: enable it
          first.
        </div>
        <form className={styles.addForm} onSubmit={handleAdd}>
          <input
            className={styles.addInput}
            type="text"
            placeholder="Name, e.g. Prowlarr"
            aria-label="Name of the new key"
            maxLength={100}
            value={name}
            onChange={(event) => setName(event.target.value)}
          />
          <Button kind={kinds.PRIMARY} type="submit" isDisabled={!name.trim() || add.isPending}>
            Add
          </Button>
        </form>

        {isLoading ? <LoadingIndicator /> : null}
        {error ? <Alert kind={kinds.DANGER}>Could not load the API keys: {error.message}</Alert> : null}
        {changeError ? (
          <Alert kind={kinds.DANGER}>Could not change the API keys: {changeError.message}</Alert>
        ) : null}
        {data && data.length === 0 ? <div className={styles.muted}>No API key yet.</div> : null}
        {data && data.length > 0 ? (
          <Table columns={columns}>
            <TableBody>
              {data.map((apiKey) => (
                <TableRow key={apiKey.id}>
                  <TableRowCell data-cell="name">{apiKey.name}</TableRowCell>
                  <TableRowCell data-cell="wide">
                    <KeyCell apiKey={apiKey} />
                  </TableRowCell>
                  <TableRowCell data-label="Successes">{apiKey.successCount}</TableRowCell>
                  <TableRowCell data-label="Errors">{apiKey.errorCount}</TableRowCell>
                  <TableRowCell data-cell="actions">
                    <IconButton
                      name={apiKey.enabled ? icons.CHECK_SQUARE : icons.SQUARE}
                      title={apiKey.enabled ? 'Enabled: click to disable' : 'Disabled: click to enable'}
                      isDisabled={setEnabled.isPending}
                      onPress={() => setEnabled.mutate({ id: apiKey.id, enabled: !apiKey.enabled })}
                    />
                    <IconButton
                      name={icons.DELETE}
                      title="Delete"
                      isDisabled={remove.isPending}
                      onPress={() => setToDelete(apiKey)}
                    />
                  </TableRowCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        ) : null}
      </PageContentBody>

      <ConfirmModal
        isOpen={!!toDelete}
        kind={kinds.DANGER}
        title="Delete API Key"
        message={`Are you sure you want to delete the API key '${toDelete?.name ?? ''}'? What uses it can no longer log in.`}
        confirmLabel="Delete"
        onConfirm={() => {
          if (toDelete) {
            remove.mutate(toDelete.id);
          }

          setToDelete(null);
        }}
        onCancel={() => setToDelete(null)}
      />
    </PageContent>
  );
}

export default ApiKeysPage;
