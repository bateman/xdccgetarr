import classNames from 'classnames';
import React, { useState } from 'react';
import { useAddApiKey, useSetApiKeyEnabled } from 'Api/hooks';
import { ApiKey } from 'Api/types';
import Alert from 'Components/Alert';
import CheckInput from 'Components/Form/CheckInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import TextInput from 'Components/Form/TextInput';
import Button from 'Components/Link/Button';
import ClipboardButton from 'Components/Link/ClipboardButton';
import SpinnerButton from 'Components/Link/SpinnerButton';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { kinds, sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import formInputStyles from 'Components/Form/FormInput.module.css';
import styles from './EditModal.module.css';

interface EditApiKeyModalContentProps {
  // none: a new key
  apiKey?: ApiKey;
  onModalClose: () => void;
  onDeleteApiKeyPress?: () => void;
}

// As Sonarr's edit modals of Settings › Connect: the fields, then Delete on the left
// of the footer, Cancel and Save on the right. XG cannot rename a key: its name is
// read-only once it is there, and the key is shown with a copy button.
function EditApiKeyModalContent({ apiKey, onModalClose, onDeleteApiKeyPress }: EditApiKeyModalContentProps) {
  const add = useAddApiKey();
  const setEnabled = useSetApiKeyEnabled();
  const [name, setName] = useState(apiKey?.name ?? '');
  // as XG: a new key starts disabled
  const [enabled, setEnabledValue] = useState(apiKey?.enabled ?? false);

  const isSaving = add.isPending || setEnabled.isPending;
  const saveError = add.error ?? setEnabled.error;

  const handleSavePress = () => {
    if (!apiKey) {
      if (name.trim()) {
        add.mutate({ name: name.trim(), enabled }, { onSuccess: onModalClose });
      }
    } else if (enabled !== apiKey.enabled) {
      setEnabled.mutate({ id: apiKey.id, enabled }, { onSuccess: onModalClose });
    } else {
      onModalClose();
    }
  };

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader subtitle={apiKey?.name}>{apiKey ? 'Edit API Key' : 'Add API Key'}</ModalHeader>

      <ModalBody className={styles.body}>
        {saveError ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {saveError.message}
          </Alert>
        ) : null}

        <FormRow>
          <FormLabel name="name">{translate('Name')}</FormLabel>
          <FormInputHelpText text="What uses the key, e.g. Prowlarr" />
          <TextInput
            id="name"
            name="name"
            value={name}
            readOnly={!!apiKey}
            autoFocus={!apiKey}
            onChange={({ value }) => setName(value)}
          />
        </FormRow>

        <FormRow>
          <FormLabel name="enabled">{translate('Enable')}</FormLabel>
          <FormInputHelpText text="Only an enabled key logs in" />
          <CheckInput id="enabled" name="enabled" value={enabled} onChange={({ value }) => setEnabledValue(value)} />
        </FormRow>

        {apiKey ? (
          <FormRow>
            <FormLabel name="key">{translate('ApiKey')}</FormLabel>
            <FormInputHelpText text="What Prowlarr, Sonarr and Radarr send" />
            <div className={formInputStyles.inputGroupContainer}>
              <div className={classNames(formInputStyles.inputGroup, formInputStyles.hasButtons)}>
                <div className={formInputStyles.inputContainer}>
                  <TextInput
                    id="key"
                    name="key"
                    value={apiKey.key}
                    readOnly={true}
                    hasButton={true}
                    onChange={() => undefined}
                  />
                </div>
                <ClipboardButton value={apiKey.key} kind={kinds.DEFAULT} />
              </div>
            </div>
          </FormRow>
        ) : null}
      </ModalBody>

      <ModalFooter>
        {apiKey ? (
          <Button className={styles.deleteButton} kind={kinds.DANGER} onPress={onDeleteApiKeyPress}>
            {translate('Delete')}
          </Button>
        ) : null}

        <Button onPress={onModalClose}>{translate('Cancel')}</Button>

        <SpinnerButton isSpinning={isSaving} isDisabled={!apiKey && !name.trim()} onPress={handleSavePress}>
          {translate('Save')}
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

interface EditApiKeyModalProps extends EditApiKeyModalContentProps {
  isOpen: boolean;
}

function EditApiKeyModal({ isOpen, onModalClose, ...otherProps }: EditApiKeyModalProps) {
  return (
    <Modal size={sizes.MEDIUM} isOpen={isOpen} onModalClose={onModalClose}>
      <EditApiKeyModalContent {...otherProps} onModalClose={onModalClose} />
    </Modal>
  );
}

export default EditApiKeyModal;
