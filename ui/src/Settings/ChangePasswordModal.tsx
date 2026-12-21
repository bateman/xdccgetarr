// The username or the web password, in a modal of its own as Sonarr's edit modals: XG
// wants the current password too (a browser left logged in does not tell it: no page of
// XG sends it), and the change is saved on its own, not with the page's Save Changes.
import React, { useState } from 'react';
import { useChangePassword } from 'Api/hooks';
import Alert from 'Components/Alert';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import PasswordInput from 'Components/Form/PasswordInput';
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

export type CredentialChange = 'username' | 'password';

// as XG checks it: the first ':' of Basic ends the username
export function usernameError(username: string) {
  return username.includes(':') ? "Must not contain ':'" : undefined;
}

interface ChangePasswordModalContentProps {
  what: CredentialChange;
  username: string;
  onModalClose: () => void;
}

function ChangePasswordModalContent({ what, username: currentUsername, onModalClose }: ChangePasswordModalContentProps) {
  const change = useChangePassword();
  const [current, setCurrent] = useState('');
  const [username, setUsername] = useState(currentUsername);
  const [password, setPassword] = useState('');
  const [confirmation, setConfirmation] = useState('');
  const isUsername = what === 'username';
  const isMismatch = confirmation !== '' && confirmation !== password;
  const usernameProblem = usernameError(username);
  // as XG compares them: NFC, any case
  const isSameUsername = username.normalize('NFC').toLowerCase() === currentUsername.normalize('NFC').toLowerCase();
  const canSave =
    current !== '' &&
    (isUsername
      ? username.trim() !== '' && !usernameProblem && !isSameUsername
      : password.trim() !== '' && confirmation === password);

  const edit = (set: (value: string) => void) => ({ value }: { value: string }) => {
    if (change.isError) {
      change.reset();
    }
    set(value);
  };

  const handleSavePress = () => {
    if (canSave && !change.isPending) {
      change.mutate(
        isUsername ? { currentPassword: current, username } : { currentPassword: current, newPassword: password },
        { onSuccess: onModalClose }
      );
    }
  };

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>{isUsername ? 'Change Username' : 'Change Password'}</ModalHeader>

      <ModalBody className={styles.body}>
        {change.error ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {change.error.message}
          </Alert>
        ) : null}

        {isUsername ? (
          <FormRow>
            <FormLabel name="username" hasError={!!usernameProblem}>
              {translate('Username')}
            </FormLabel>
            <FormInputHelpText text="Every other browser will have to log in again" />
            <div>
              <TextInput
                id="username"
                name="username"
                value={username}
                autoComplete="username"
                autoFocus={true}
                hasError={!!usernameProblem}
                onChange={edit(setUsername)}
              />
              <FormInputHelpText text={usernameProblem} isError={true} />
            </div>
          </FormRow>
        ) : null}

        <FormRow>
          <FormLabel name="currentPassword">Current Password</FormLabel>
          <PasswordInput
            id="currentPassword"
            name="currentPassword"
            value={current}
            autoComplete="current-password"
            autoFocus={!isUsername}
            onChange={edit(setCurrent)}
          />
        </FormRow>

        {isUsername ? null : (
          <>
            <FormRow>
              <FormLabel name="newPassword">New Password</FormLabel>
              <FormInputHelpText text="Every other browser will have to log in again" />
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
          </>
        )}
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
  // closed: null
  what: CredentialChange | null;
  username: string;
  onModalClose: () => void;
}

function ChangePasswordModal({ what, username, onModalClose }: ChangePasswordModalProps) {
  return (
    <Modal size={sizes.MEDIUM} isOpen={what !== null} onModalClose={onModalClose}>
      {what ? <ChangePasswordModalContent what={what} username={username} onModalClose={onModalClose} /> : null}
    </Modal>
  );
}

export default ChangePasswordModal;
