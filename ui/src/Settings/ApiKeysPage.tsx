import React, { useState } from 'react';
import { useApiKeys, useDeleteApiKey } from 'Api/hooks';
import { ApiKey } from 'Api/types';
import Alert from 'Components/Alert';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageSectionContent from 'Components/Page/PageSectionContent';
import SectionHeading from 'Components/SectionHeading';
import AddCard from 'Components/SettingsCard/AddCard';
import SettingsCard from 'Components/SettingsCard/SettingsCard';
import settingsCardStyles from 'Components/SettingsCard/SettingsCard.module.css';
import SettingsCardStatus from 'Components/SettingsCard/SettingsCardStatus';
import { kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import EditApiKeyModal from './EditApiKeyModal';
import SettingsPage from './SettingsPage';
import styles from './Settings.module.css';

function count(n: number, one: string, many: string) {
  return `${n} ${n === 1 ? one : many}`;
}

// A key as a connection card of Sonarr's Settings › Connect: it opens its modal,
// and the delete there asks first
function ApiKeyCard({ apiKey }: { apiKey: ApiKey }) {
  const remove = useDeleteApiKey();
  const [isEditModalOpen, setIsEditModalOpen] = useState(false);
  const [isDeleteModalOpen, setIsDeleteModalOpen] = useState(false);

  return (
    <SettingsCard
      name={apiKey.name}
      aria-label={`Edit API Key, ${apiKey.name}`}
      onPress={() => setIsEditModalOpen(true)}
    >
      <SettingsCardStatus
        dot={apiKey.enabled ? 'active' : 'muted'}
        segments={[
          translate(apiKey.enabled ? 'Enabled' : 'Disabled'),
          count(apiKey.successCount, 'success', 'successes'),
          count(apiKey.errorCount, 'error', 'errors'),
        ]}
      />

      {remove.error ? <Alert kind={kinds.DANGER}>Unable to delete the API key: {remove.error.message}</Alert> : null}

      <EditApiKeyModal
        isOpen={isEditModalOpen}
        apiKey={apiKey}
        onModalClose={() => setIsEditModalOpen(false)}
        onDeleteApiKeyPress={() => {
          setIsEditModalOpen(false);
          setIsDeleteModalOpen(true);
        }}
      />

      <ConfirmModal
        isOpen={isDeleteModalOpen}
        kind={kinds.DANGER}
        title="Delete API Key"
        message={`Are you sure you want to delete the API key '${apiKey.name}'? What uses it can no longer log in.`}
        confirmLabel={translate('Delete')}
        onConfirm={() => {
          setIsDeleteModalOpen(false);
          remove.mutate(apiKey.id);
        }}
        onCancel={() => setIsDeleteModalOpen(false)}
      />
    </SettingsCard>
  );
}

function ApiKeysPage() {
  const { data, isFetching, isFetched, error } = useApiKeys();
  const [isAddModalOpen, setIsAddModalOpen] = useState(false);

  return (
    <SettingsPage title="API Keys" showSave={false}>
      <PageContentBody>
        <div className={styles.section}>
          <PageHeading scope="Settings" title="API Keys" />

          <div className={styles.pageSection}>
            <SectionHeading
              title="API Keys"
              description="Prowlarr, Sonarr and Radarr log in to XG with a key. A new key starts disabled: enable it first."
            />

            <PageSectionContent
              errorMessage="Unable to load API keys"
              error={error}
              isFetching={isFetching}
              isPopulated={isFetched}
            >
              <div className={settingsCardStyles.grid}>
                {(data ?? []).map((apiKey) => (
                  <ApiKeyCard key={apiKey.id} apiKey={apiKey} />
                ))}

                <AddCard label="Add API Key" onPress={() => setIsAddModalOpen(true)} />
              </div>

              <EditApiKeyModal isOpen={isAddModalOpen} onModalClose={() => setIsAddModalOpen(false)} />
            </PageSectionContent>
          </div>
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default ApiKeysPage;
