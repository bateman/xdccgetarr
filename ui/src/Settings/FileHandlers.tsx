// The file handlers of the General settings, as the connections of Sonarr's
// Settings › Connect: a card each, opening its modal, and Add. Saved at once, not
// with the page's Save Changes, as Sonarr's root folders and download clients.
import React, { useState } from 'react';
import { useSaveFileHandlers } from 'Api/hooks';
import { FileHandler } from 'Api/types';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import FormLabel from 'Components/Form/FormLabel';
import TextInput from 'Components/Form/TextInput';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import AddCard from 'Components/SettingsCard/AddCard';
import SettingsCard from 'Components/SettingsCard/SettingsCard';
import settingsCardStyles from 'Components/SettingsCard/SettingsCard.module.css';
import SettingsCardStatus from 'Components/SettingsCard/SettingsCardStatus';
import { kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import EditFileHandlerModal, { processesOf } from './EditFileHandlerModal';
import styles from './Settings.module.css';

function FileHandlerCard({ handlers, index }: { handlers: FileHandler[]; index: number }) {
  const remove = useSaveFileHandlers();
  const [isEditModalOpen, setIsEditModalOpen] = useState(false);
  const [isDeleteModalOpen, setIsDeleteModalOpen] = useState(false);
  const [password, setPassword] = useState('');
  const handler = handlers[index];
  const processes = processesOf(handler);

  return (
    <SettingsCard
      name={<code className={styles.code}>{handler.regex}</code>}
      title={handler.regex ?? undefined}
      aria-label={`Edit File Handler, ${handler.regex ?? ''}`}
      onPress={() => setIsEditModalOpen(true)}
    >
      <SettingsCardStatus segments={[processes.length === 1 ? '1 command' : `${processes.length} commands`]} />

      <ol className={styles.processes}>
        {processes.map((process, step) => (
          <li key={step}>
            <code className={styles.code}>
              {process.command} {process.arguments}
            </code>
          </li>
        ))}
      </ol>

      {remove.error ? <Alert kind={kinds.DANGER}>Unable to delete the file handler: {remove.error.message}</Alert> : null}

      <EditFileHandlerModal
        isOpen={isEditModalOpen}
        handlers={handlers}
        index={index}
        onModalClose={() => setIsEditModalOpen(false)}
        onDeletePress={() => {
          setIsEditModalOpen(false);
          setIsDeleteModalOpen(true);
        }}
      />

      <ConfirmModal
        isOpen={isDeleteModalOpen}
        kind={kinds.DANGER}
        title="Delete File Handler"
        message={
          <>
            <p>Are you sure you want to delete the file handler &apos;{handler.regex ?? ''}&apos;? XG no longer runs its commands.</p>
            <FormLabel name="deleteFileHandlerPassword">Password</FormLabel>
            <TextInput
              id="deleteFileHandlerPassword"
              name="deleteFileHandlerPassword"
              type="password"
              autoComplete="current-password"
              value={password}
              onChange={({ value }) => setPassword(value)}
            />
          </>
        }
        confirmLabel={translate('Delete')}
        onConfirm={() => {
          setIsDeleteModalOpen(false);
          remove.mutate({ fileHandlers: handlers.filter((_, i) => i !== index), password });
          setPassword('');
        }}
        onCancel={() => {
          setIsDeleteModalOpen(false);
          setPassword('');
        }}
      />
    </SettingsCard>
  );
}

function FileHandlers({ handlers }: { handlers: FileHandler[] }) {
  const [isAddModalOpen, setIsAddModalOpen] = useState(false);

  return (
    <FieldSet legend="File Handlers" caption="Commands XG runs on every finished file whose full path matches">
      <div className={settingsCardStyles.grid}>
        {handlers.map((_, index) => (
          // XG names them by their place only
          <FileHandlerCard key={index} handlers={handlers} index={index} />
        ))}

        <AddCard label="Add File Handler" onPress={() => setIsAddModalOpen(true)} />
      </div>

      <EditFileHandlerModal isOpen={isAddModalOpen} handlers={handlers} onModalClose={() => setIsAddModalOpen(false)} />
    </FieldSet>
  );
}

export default FileHandlers;
