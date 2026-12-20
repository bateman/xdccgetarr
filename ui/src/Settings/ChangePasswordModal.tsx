// The web password, in a modal of its own as Sonarr's edit modals: XG wants the
// current one too (a browser left logged in does not tell it: no page of XG sends
// it), and the change is saved on its own, not with the page's Save Changes.
import React, { useState } from 'react';
import { useChangePassword } from 'Api/hooks';
import Alert from 'Components/Alert';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import PasswordInput from 'Components/Form/PasswordInput';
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

function ChangePasswordModalContent({ onModalClose }: { onModalClose: () => void }) {
  const change = useChangePassword();
  const [current, setCurrent] = useState('');
  const [password, setPassword] = useState('');
  const [confirmation, setConfirmation] = useState('');
  const isMismatch = confirmation !== '' && confirmation !== password;
  const canSave = current !== '' && password.trim() !== '' && confirmation === password;

  const edit = (set: (value: string) => void) => ({ value }: { value: string }) => {
    if (change.isError) {
      change.reset();
    }
    set(value);
  };

  const handleSavePress = () => {
    if (canSave && !change.isPending) {
      change.mutate({ currentPassword: current, newPassword: password }, { onSuccess: onModalClose });
    }
  };

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>Change Password</ModalHeader>

      <ModalBody className={styles.body}>
        {change.error ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {change.error.message}
          </Alert>
        ) : null}

        <FormRow>
          <FormLabel name="currentPassword">Current Password</FormLabel>
          <PasswordInput
            id="currentPassword"
            name="currentPassword"
            value={current}
            autoComplete="current-password"
            autoFocus={true}
            onChange={edit(setCurrent)}
          />
        </FormRow>

        <FormRow>
          <FormLabel name="newPassword">New Password</FormLabel>
          <FormInputHelpText text="Every other browser, and the old interface, will have to log in again" />
          <PasswordInput id="newPassword" name="newPassword" value={password} onChange={edit(setPassword)} />
        </FormRow>

        <FormRow>
          <FormLabel name="passwordConfirmation" hasError={isMismatch}>
            Password Confirmation
          </FormLabel>
          <div>
            <PasswordInput
              id="passwordConfirmation"
              name="passwordConfirmation"
              value={confirmation}
              hasError={isMismatch}
              onChange={edit(setConfirmation)}
            />
            <FormInputHelpText text={isMismatch ? 'Must match the new password' : undefined} isError={true} />
          </div>
        </FormRow>
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Cancel')}</Button>

        <SpinnerButton isSpinning={change.isPending} isDisabled={!canSave} onPress={handleSavePress}>
          {translate('Save')}
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

interface ChangePasswordModalProps {
  isOpen: boolean;
  onModalClose: () => void;
}

function ChangePasswordModal({ isOpen, onModalClose }: ChangePasswordModalProps) {
  return (
    <Modal size={sizes.MEDIUM} isOpen={isOpen} onModalClose={onModalClose}>
      <ChangePasswordModalContent onModalClose={onModalClose} />
    </Modal>
  );
}

export default ChangePasswordModal;
