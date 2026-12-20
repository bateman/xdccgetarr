import React, { useState } from 'react';
import { useAddServer } from 'Api/hooks';
import Alert from 'Components/Alert';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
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
import styles from 'Settings/EditModal.module.css';

interface AddServerModalContentProps {
  onModalClose: () => void;
}

// As Sonarr's add modals: the fields, Cancel and Save; it closes once XG has the server
function AddServerModalContent({ onModalClose }: AddServerModalContentProps) {
  const add = useAddServer();
  const [name, setName] = useState('');
  const [port, setPort] = useState('');
  const isTls = /^ircs:\/\//i.test(name.trim());
  const portNumber = Number(port.trim());
  // as the general settings: a whole number in range, or empty for the default
  const portError =
    port.trim() && !(/^\d+$/.test(port.trim()) && portNumber >= 1 && portNumber <= 65535)
      ? 'A whole number from 1 to 65535'
      : undefined;

  const handleSavePress = () => {
    if (name.trim() && !portError) {
      add.mutate(
        { name: name.trim(), port: port.trim() ? portNumber : undefined },
        { onSuccess: onModalClose }
      );
    }
  };

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>Add Server</ModalHeader>

      <ModalBody className={styles.body}>
        {add.error ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {add.error.message}
          </Alert>
        ) : null}

        <FormRow>
          <FormLabel name="name">Server</FormLabel>
          <FormInputHelpText text="The host of the network, e.g. irc.example.org; ircs://irc.example.org for TLS" />
          <TextInput
            id="name"
            name="name"
            value={name}
            autoFocus={true}
            onChange={({ value }) => {
              if (add.isError) add.reset();
              setName(value);
            }}
          />
        </FormRow>

        <FormRow>
          <FormLabel name="port" hasError={!!portError}>
            Port
          </FormLabel>
          <FormInputHelpText text={`Empty for ${isTls ? '6697, the port of ircs://' : '6667, or 6697 for ircs://'}`} />
          <div>
            <TextInput
              id="port"
              name="port"
              type="number"
              min={1}
              max={65535}
              placeholder={isTls ? '6697' : '6667'}
              value={port}
              hasError={!!portError}
              onChange={({ value }) => setPort(value)}
            />
            <FormInputHelpText text={portError} isError={true} />
          </div>
        </FormRow>
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Cancel')}</Button>

        <SpinnerButton isSpinning={add.isPending} isDisabled={!name.trim() || !!portError} onPress={handleSavePress}>
          {translate('Save')}
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

interface AddServerModalProps extends AddServerModalContentProps {
  isOpen: boolean;
}

function AddServerModal({ isOpen, onModalClose }: AddServerModalProps) {
  return (
    <Modal size={sizes.MEDIUM} isOpen={isOpen} onModalClose={onModalClose}>
      <AddServerModalContent onModalClose={onModalClose} />
    </Modal>
  );
}

export default AddServerModal;
