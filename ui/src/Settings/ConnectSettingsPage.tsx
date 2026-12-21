// Settings › Connect, as Sonarr's: a card per connection with the events it is sent for, the
// "+" card opening the list of providers, then the add/edit modal (EditConnectionModal).
import React, { useState } from 'react';
import { useConnectionSchema, useConnections, useDeleteConnection } from 'Api/hooks';
import { Connection } from 'Api/types';
import Alert from 'Components/Alert';
import Button from 'Components/Link/Button';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageSectionContent from 'Components/Page/PageSectionContent';
import SectionHeading from 'Components/SectionHeading';
import AddCard from 'Components/SettingsCard/AddCard';
import SettingsCard from 'Components/SettingsCard/SettingsCard';
import settingsCardStyles from 'Components/SettingsCard/SettingsCard.module.css';
import SettingsCardStatus from 'Components/SettingsCard/SettingsCardStatus';
import { kinds, sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import EditConnectionModal, { TRIGGERS } from './EditConnectionModal';
import SettingsPage from './SettingsPage';
import styles from './Settings.module.css';

function triggersOf(connection: Connection) {
  return TRIGGERS.filter((t) => t.name !== 'includeHealthWarnings' && connection[t.name]).map((t) => t.label);
}

function ConnectionCard({ connection }: { connection: Connection }) {
  const remove = useDeleteConnection();
  const [isEditModalOpen, setIsEditModalOpen] = useState(false);
  const [isDeleteModalOpen, setIsDeleteModalOpen] = useState(false);
  const triggers = triggersOf(connection);

  return (
    <SettingsCard
      name={connection.name}
      aria-label={`Edit Connection, ${connection.name}`}
      onPress={() => setIsEditModalOpen(true)}
    >
      <SettingsCardStatus
        dot={triggers.length > 0 ? 'active' : 'muted'}
        segments={[connection.implementationName, ...(triggers.length > 0 ? triggers : [translate('Disabled')])]}
      />

      {remove.error ? <Alert kind={kinds.DANGER}>Unable to delete the connection: {remove.error.message}</Alert> : null}

      <EditConnectionModal
        isOpen={isEditModalOpen}
        connection={connection}
        onModalClose={() => setIsEditModalOpen(false)}
        onDeletePress={() => {
          setIsEditModalOpen(false);
          setIsDeleteModalOpen(true);
        }}
      />

      <ConfirmModal
        isOpen={isDeleteModalOpen}
        kind={kinds.DANGER}
        title="Delete Connection"
        message={`Are you sure you want to delete the connection '${connection.name}'?`}
        confirmLabel={translate('Delete')}
        onConfirm={() => {
          setIsDeleteModalOpen(false);
          remove.mutate(connection.id);
        }}
        onCancel={() => setIsDeleteModalOpen(false)}
      />
    </SettingsCard>
  );
}

// Sonarr's AddNotificationModal: the providers, one of them opens the edit modal
function AddConnectionModal({ isOpen, onModalClose }: { isOpen: boolean; onModalClose: () => void }) {
  const { data, error } = useConnectionSchema();
  const [chosen, setChosen] = useState<Connection | null>(null);

  const close = () => {
    setChosen(null);
    onModalClose();
  };

  if (chosen) {
    return <EditConnectionModal isOpen={isOpen} connection={chosen} onModalClose={close} />;
  }

  return (
    <Modal size={sizes.MEDIUM} isOpen={isOpen} onModalClose={close}>
      <ModalContent onModalClose={close}>
        <ModalHeader>Add Connection</ModalHeader>
        <ModalBody>
          {error ? <Alert kind={kinds.DANGER}>Unable to load the connection types: {error.message}</Alert> : null}
          <div className={settingsCardStyles.grid}>
            {(data ?? []).map((schema) => (
              <SettingsCard
                key={schema.implementation}
                name={schema.implementationName}
                aria-label={`Add ${schema.implementationName}`}
                onPress={() => setChosen({ ...schema, id: 0, name: schema.implementationName })}
              />
            ))}
          </div>
        </ModalBody>
        <ModalFooter>
          <Button onPress={close}>{translate('Close')}</Button>
        </ModalFooter>
      </ModalContent>
    </Modal>
  );
}

function ConnectSettingsPage() {
  const { data, isFetching, isFetched, error } = useConnections();
  const [isAddModalOpen, setIsAddModalOpen] = useState(false);

  return (
    <SettingsPage title="Connect" showSave={false}>
      <PageContentBody>
        <div className={styles.section}>
          <PageHeading scope="Settings" title="Connect" />

          <div className={styles.pageSection}>
            <SectionHeading
              title="Connections"
              description="Where XG tells what happened: a Discord channel or a webhook of your own."
            />

            <PageSectionContent
              errorMessage="Unable to load connections"
              error={error}
              isFetching={isFetching}
              isPopulated={isFetched}
            >
              <div className={settingsCardStyles.grid}>
                {(data ?? []).map((connection) => (
                  <ConnectionCard key={connection.id} connection={connection} />
                ))}

                <AddCard label="Add Connection" onPress={() => setIsAddModalOpen(true)} />
              </div>

              {isAddModalOpen ? (
                <AddConnectionModal isOpen={true} onModalClose={() => setIsAddModalOpen(false)} />
              ) : null}
            </PageSectionContent>
          </div>
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default ConnectSettingsPage;
