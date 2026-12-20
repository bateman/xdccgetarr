import React, { useState } from 'react';
import { useAddChannel, useUpdateChannel } from 'Api/hooks';
import { Channel } from 'Api/types';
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

// as XG takes it (ChannelMessage.MaxBytes): it goes to IRC in one line
const MAX_MESSAGE_BYTES = 400;

// what is wrong with a message for XG, nothing when it may go
export function messageError(message: string) {
  // eslint-disable-next-line no-control-regex
  if (/[\u0000-\u001f\u007f-\u009f]/.test(message)) {
    return 'One line, without control characters';
  }

  return new TextEncoder().encode(message).length > MAX_MESSAGE_BYTES
    ? `At most ${MAX_MESSAGE_BYTES} bytes: an accent counts 2, an emoji 4`
    : undefined;
}

interface EditChannelModalContentProps {
  serverGuid: string;
  serverName?: string;
  // the one to edit; none: a new one
  channel?: Channel;
  onModalClose: () => void;
}

// As Sonarr's edit modals: the fields, Cancel and Save; it closes once XG has the
// channel. XG cannot rename a channel: its name is read-only once it is there
function EditChannelModalContent({ serverGuid, serverName, channel, onModalClose }: EditChannelModalContentProps) {
  const add = useAddChannel();
  const update = useUpdateChannel();
  const [name, setName] = useState(channel?.name ?? '');
  const [message, setMessage] = useState(channel?.messageAfterConnect ?? '');
  const saveError = add.error ?? update.error;
  const error = messageError(message);
  const canSave = !!name.trim() && !error;

  const reset = () => {
    if (add.isError) add.reset();
    if (update.isError) update.reset();
  };

  const handleSavePress = () => {
    if (!canSave) {
      return;
    }

    if (!channel) {
      add.mutate({ serverGuid, name: name.trim(), messageAfterConnect: message.trim() ? message : undefined }, { onSuccess: onModalClose });
    } else if (message !== (channel.messageAfterConnect ?? '')) {
      // empty clears it
      update.mutate({ guid: channel.guid, messageAfterConnect: message }, { onSuccess: onModalClose });
    } else {
      onModalClose();
    }
  };

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader subtitle={serverName}>{channel ? 'Edit Channel' : 'Add Channel'}</ModalHeader>

      <ModalBody className={styles.body}>
        {saveError ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {saveError.message}
          </Alert>
        ) : null}

        <FormRow>
          <FormLabel name="name">Channel</FormLabel>
          <FormInputHelpText text={channel ? undefined : 'e.g. #example; the # can be left out'} />
          <TextInput
            id="name"
            name="name"
            value={name}
            readOnly={!!channel}
            autoFocus={!channel}
            onChange={({ value }) => {
              reset();
              setName(value);
            }}
          />
        </FormRow>

        <FormRow>
          <FormLabel name="messageAfterConnect" hasError={!!error}>
            Message After Join
          </FormLabel>
          <FormInputHelpText text="XG says it in the channel a few seconds after every join, as written: e.g. a channel's !rules. Empty for nothing" />
          <div>
            <TextInput
              id="messageAfterConnect"
              name="messageAfterConnect"
              value={message}
              hasError={!!error}
              autoFocus={!!channel}
              onChange={({ value }) => {
                reset();
                setMessage(value);
              }}
            />
            <FormInputHelpText text={error} isError={true} />
          </div>
        </FormRow>
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Cancel')}</Button>

        <SpinnerButton isSpinning={add.isPending || update.isPending} isDisabled={!canSave} onPress={handleSavePress}>
          {translate('Save')}
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

interface EditChannelModalProps extends EditChannelModalContentProps {
  isOpen: boolean;
}

function EditChannelModal({ isOpen, onModalClose, ...otherProps }: EditChannelModalProps) {
  return (
    <Modal size={sizes.MEDIUM} isOpen={isOpen} onModalClose={onModalClose}>
      <EditChannelModalContent {...otherProps} onModalClose={onModalClose} />
    </Modal>
  );
}

export default EditChannelModal;
