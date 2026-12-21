// The add/edit modal of a connection, as Sonarr's EditNotificationModal: Name, the triggers,
// the provider's fields, then Delete on the left of the footer, Test, Cancel and Save on the right.
// A password, a Discord webhook's token or a URL's query comes masked and stays so unless typed again.
import React, { useState } from 'react';
import { useSaveConnection, useTestConnection } from 'Api/hooks';
import { ConnectField, Connection } from 'Api/types';
import Alert from 'Components/Alert';
import CheckInput from 'Components/Form/CheckInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import SelectInput from 'Components/Form/SelectInput';
import TextInput from 'Components/Form/TextInput';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { kinds, sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import styles from './EditModal.module.css';

type Trigger = 'onGrab' | 'onDownload' | 'onFailure' | 'onHealthIssue' | 'includeHealthWarnings' | 'onHealthRestored';

// Sonarr's triggers that XG has, and its own On Failure
export const TRIGGERS: { name: Trigger; label: string; help: string }[] = [
  { name: 'onGrab', label: 'On Grab', help: 'XG asks a bot for a packet: from Sonarr, Radarr or the interface' },
  { name: 'onDownload', label: 'On Download', help: 'A file is finished and in the download folder' },
  { name: 'onFailure', label: 'On Failure', help: 'A download failed for good: the bot refused it, sent wrong data, or a job failed' },
  { name: 'onHealthIssue', label: 'On Health Issue', help: 'A problem of System › Status appears' },
  { name: 'includeHealthWarnings', label: 'Include Health Warnings', help: 'Health warnings too, not only errors' },
  { name: 'onHealthRestored', label: 'On Health Restored', help: 'A problem of System › Status is gone' },
];

interface EditConnectionModalContentProps {
  // a saved connection, or a provider's template for a new one
  connection: Connection;
  onModalClose: () => void;
  onDeletePress?: () => void;
}

function FieldInput({ field, onChange }: { field: ConnectField; onChange: (value: string) => void }) {
  if (field.type === 'select') {
    return (
      <SelectInput
        id={field.name}
        name={field.name}
        value={field.value}
        values={(field.selectOptions ?? []).map((option) => ({ key: option, value: option }))}
        onChange={({ value }) => onChange(String(value))}
      />
    );
  }

  return (
    <TextInput
      id={field.name}
      name={field.name}
      type={field.type === 'password' ? 'password' : 'text'}
      autoComplete={field.type === 'password' ? 'new-password' : 'off'}
      value={field.value}
      onChange={({ value }: { value: string }) => onChange(value)}
    />
  );
}

function EditConnectionModalContent({ connection, onModalClose, onDeletePress }: EditConnectionModalContentProps) {
  const save = useSaveConnection();
  const test = useTestConnection();
  const [draft, setDraft] = useState<Connection>(connection);
  const [showErrors, setShowErrors] = useState(false);
  // XG's web password: saving a connection asks for it every time, also where the login is skipped
  const [password, setPassword] = useState('');
  const isNew = !connection.id;
  const missing = !draft.name.trim() || draft.fields.some((f) => f.required && !f.value.trim());

  const change = (changes: Partial<Connection>) => {
    save.reset();
    test.reset();
    setDraft({ ...draft, ...changes });
  };

  const changeField = (name: string, value: string) =>
    change({ fields: draft.fields.map((f) => (f.name === name ? { ...f, value } : f)) });

  const handleSavePress = () => {
    if (missing || !password) {
      setShowErrors(true);

      return;
    }

    save.mutate({ connection: draft, password }, { onSuccess: onModalClose });
  };

  // a saved one is tested with its saved secrets: that needs the password too
  const handleTestPress = () => {
    if (missing || (!isNew && !password)) {
      setShowErrors(true);

      return;
    }

    test.mutate({ connection: draft, password: isNew ? undefined : password });
  };

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>
        {isNew ? 'Add' : 'Edit'} Connection - {draft.implementationName}
      </ModalHeader>

      <ModalBody className={styles.body}>
        {save.error ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {save.error.message}
          </Alert>
        ) : null}
        {test.error ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            Test failed: {test.error.message}
          </Alert>
        ) : null}
        {test.isSuccess ? (
          <Alert className={styles.error} kind={kinds.SUCCESS}>
            Test message sent
          </Alert>
        ) : null}

        <FormRow>
          <FormLabel name="name">{translate('Name')}</FormLabel>
          <TextInput
            id="name"
            name="name"
            value={draft.name}
            hasError={showErrors && !draft.name.trim()}
            autoFocus={isNew}
            onChange={({ value }) => change({ name: value })}
          />
        </FormRow>

        <FormRow>
          <FormLabel name="triggers">Notification Triggers</FormLabel>
          <div>
            <FormInputHelpText text="Select which events should trigger this notification" />
            {TRIGGERS.map((trigger) => (
              <div key={trigger.name}>
                <CheckInput
                  id={trigger.name}
                  name={trigger.name}
                  ariaLabel={trigger.label}
                  value={draft[trigger.name]}
                  helpText={`${trigger.label}: ${trigger.help}`}
                  isDisabled={trigger.name === 'includeHealthWarnings' && !draft.onHealthIssue && !draft.onHealthRestored}
                  onChange={({ value }) => change({ [trigger.name]: value } as Partial<Connection>)}
                />
              </div>
            ))}
          </div>
        </FormRow>

        {draft.fields.map((field) => (
          <FormRow key={field.name}>
            <FormLabel name={field.name} hasError={showErrors && field.required && !field.value.trim()}>
              {field.label}
            </FormLabel>
            {field.helpText ? <FormInputHelpText text={field.helpText} /> : null}
            <FieldInput field={field} onChange={(value) => changeField(field.name, value)} />
          </FormRow>
        ))}

        <FormRow>
          <FormLabel name="connectionPassword" hasError={showErrors && !password}>
            Password
          </FormLabel>
          <FormInputHelpText text="XG's web password: saving a connection asks for it every time, also where the login is skipped" />
          <TextInput
            id="connectionPassword"
            name="connectionPassword"
            type="password"
            autoComplete="current-password"
            value={password}
            hasError={showErrors && !password}
            onChange={({ value }: { value: string }) => {
              save.reset();
              test.reset();
              setPassword(value);
            }}
          />
        </FormRow>
      </ModalBody>

      <ModalFooter>
        {!isNew ? (
          <Button className={styles.deleteButton} kind={kinds.DANGER} onPress={onDeletePress}>
            {translate('Delete')}
          </Button>
        ) : null}

        <SpinnerButton isSpinning={test.isPending} onPress={handleTestPress}>
          {translate('Test')}
        </SpinnerButton>

        <Button onPress={onModalClose}>{translate('Cancel')}</Button>

        <SpinnerButton isSpinning={save.isPending} onPress={handleSavePress}>
          {translate('Save')}
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

interface EditConnectionModalProps extends EditConnectionModalContentProps {
  isOpen: boolean;
}

function EditConnectionModal({ isOpen, onModalClose, ...otherProps }: EditConnectionModalProps) {
  return (
    <Modal size={sizes.MEDIUM} isOpen={isOpen} onModalClose={onModalClose}>
      <EditConnectionModalContent {...otherProps} onModalClose={onModalClose} />
    </Modal>
  );
}

export default EditConnectionModal;
