import React, { useState } from 'react';
import { useAddChannel } from 'Api/hooks';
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
import styles from 'Settings/EditModal.module.css';
import translate from 'Utilities/String/translate';

interface AddChannelModalContentProps {
  serverGuid: string;
  serverName?: string;
  onModalClose: () => void;
}

// As Sonarr's add modals: the name, Cancel and Save; it closes once XG has the channel
function AddChannelModalContent({ serverGuid, serverName, onModalClose }: AddChannelModalContentProps) {
  const add = useAddChannel();
  const [name, setName] = useState('');

  const handleSavePress = () => {
    if (name.trim()) {
      add.mutate({ serverGuid, name: name.trim() }, { onSuccess: onModalClose });
    }
  };

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader subtitle={serverName}>Add Channel</ModalHeader>

      <ModalBody className={styles.body}>
        {add.error ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {add.error.message}
          </Alert>
        ) : null}

        <FormRow>
          <FormLabel name="name">Channel</FormLabel>
          <FormInputHelpText text="e.g. #example; the # can be left out" />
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
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Cancel')}</Button>

        <SpinnerButton isSpinning={add.isPending} isDisabled={!name.trim()} onPress={handleSavePress}>
          {translate('Save')}
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

interface AddChannelModalProps extends AddChannelModalContentProps {
  isOpen: boolean;
}

function AddChannelModal({ isOpen, onModalClose, ...otherProps }: AddChannelModalProps) {
  return (
    <Modal size={sizes.MEDIUM} isOpen={isOpen} onModalClose={onModalClose}>
      <AddChannelModalContent {...otherProps} onModalClose={onModalClose} />
    </Modal>
  );
}

export default AddChannelModal;
