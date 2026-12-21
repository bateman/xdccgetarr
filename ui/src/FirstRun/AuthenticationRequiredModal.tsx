// Based on Sonarr's FirstRun/AuthenticationRequiredModal.tsx and
// AuthenticationRequiredModalContent.tsx (GPL-3.0-or-later), modified for XDCCGetarr on
// 2026-12-21: no OIDC; it asks while the web password is still the one every XG starts with.
// The username and password go first (PUT /password, the default as the current password):
// its answer is the cookie that keeps this browser in whatever the requirement becomes.
// Then Authentication Required and Allowed Hosts, as the settings page saves them (a change
// that needs a confirmation asks first). The window stays until both are saved.
import React, { useEffect, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { ApiError } from 'Api/client';
import { useChangePassword, useConfig, useSaveConfig } from 'Api/hooks';
import { AuthState, ConfigUpdate, XgConfig } from 'Api/types';
import Alert from 'Components/Alert';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import PasswordInput from 'Components/Form/PasswordInput';
import SelectInput from 'Components/Form/SelectInput';
import TextInput from 'Components/Form/TextInput';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import SpinnerButton from 'Components/Link/SpinnerButton';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { kinds, sizes } from 'Helpers/Props';
import { usernameError } from 'Settings/ChangePasswordModal';
import { AUTHENTICATION_REQUIRED, authenticationMethods } from 'Settings/securityOptions';
import translate from 'Utilities/String/translate';

// the web password of a new XG, as the server's Auth.DefaultPassword: the current one to change
export const DEFAULT_PASSWORD = 'xgisgreat';

// PasswordChange.WrongCurrent: the default is no longer the password
const WRONG_CURRENT = 'The current password is wrong';

function onModalClose() {
  // No-op: it closes once XG has a password of the owner's own
}

const hostsOf = (text: string) =>
  text
    .split(',')
    .map((host) => host.trim())
    .filter((host) => host !== '');

function AuthenticationRequiredModalContent({ config, onDone }: { config: XgConfig; onDone: () => void }) {
  const queryClient = useQueryClient();
  const saveConfig = useSaveConfig();
  const changePassword = useChangePassword();
  const fromEnvironment = (name: string) => config.fromEnvironment?.includes(name) ?? false;
  const [required, setRequired] = useState<string>(config.authenticationRequired ?? 'enabled');
  const [allowedHosts, setAllowedHosts] = useState((config.allowedHosts ?? []).join(', '));
  const [username, setUsername] = useState(config.username ?? '');
  const [password, setPassword] = useState('');
  const [confirmation, setConfirmation] = useState('');
  const [showErrors, setShowErrors] = useState(false);
  const [confirmChanges, setConfirmChanges] = useState<string[] | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // a retry, or the confirmation round, does not send it again: XG has it already
  const [passwordSaved, setPasswordSaved] = useState(false);

  const isUsernameMissing = username.trim() === '';
  const usernameProblem = usernameError(username);
  const isPasswordMissing = password.trim() === '';
  const isMismatch = confirmation !== password;
  const isDefault = password === DEFAULT_PASSWORD;

  const edit = (set: (value: string) => void) => ({ value }: { value: string }) => {
    setError(null);
    setConfirmChanges(null);
    set(value);
  };

  const handleSavePress = async () => {
    if (!passwordSaved && (isUsernameMissing || !!usernameProblem || isPasswordMissing || isMismatch || isDefault)) {
      setShowErrors(true);

      return;
    }

    setIsSaving(true);
    setError(null);

    try {
      if (!passwordSaved) {
        try {
          await changePassword.mutateAsync({
            currentPassword: DEFAULT_PASSWORD,
            newPassword: password,
            // the environment's is not XG's to change
            ...(fromEnvironment('username') ? {} : { username }),
          });
        } catch (e) {
          // no longer the default: changed in another tab, or its answer was lost. Done, if XG says so
          if (e instanceof ApiError && e.status === 400 && e.message === WRONG_CURRENT) {
            await queryClient.invalidateQueries({ queryKey: ['auth'] });

            if (!queryClient.getQueryData<AuthState>(['auth'])?.passwordIsDefault) {
              onDone();

              return;
            }
          }

          throw e;
        }

        setPasswordSaved(true);
        // nothing of it kept in the page
        setPassword('');
        setConfirmation('');
      }

      const update: ConfigUpdate = {};

      if (!fromEnvironment('authenticationRequired') && required !== config.authenticationRequired) {
        update.authenticationRequired = required as XgConfig['authenticationRequired'];
      }

      const hosts = hostsOf(allowedHosts);

      if (!fromEnvironment('allowedHosts') && hosts.join(',') !== (config.allowedHosts ?? []).join(',')) {
        update.allowedHosts = hosts;
      }

      if (Object.keys(update).length > 0) {
        try {
          await saveConfig.mutateAsync(confirmChanges ? { ...update, confirm: true } : update);
        } catch (e) {
          const body = e instanceof ApiError ? e.body : undefined;

          if (body?.confirmationRequired && Array.isArray(body.changes) && !confirmChanges) {
            setConfirmChanges(body.changes.map(String));

            return;
          }

          throw e;
        }
      }

      // both saved: XG no longer reports the default, and the window goes
      await queryClient.invalidateQueries();
      onDone();
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <ModalContent showCloseButton={false} onModalClose={onModalClose}>
      <ModalHeader>{translate('AuthenticationRequired')}</ModalHeader>

      <ModalBody>
        <Alert kind={kinds.WARNING}>{translate('AuthenticationRequiredWarning')}</Alert>

        <FormRow>
          <FormLabel name="authenticationMethod">{translate('AuthenticationMethod')}</FormLabel>
          <FormInputHelpText text={translate('AuthenticationMethodHelpText')} />
          <SelectInput
            id="authenticationMethod"
            name="authenticationMethod"
            value={config.authenticationMethod ?? 'forms'}
            values={authenticationMethods(config)}
            isDisabled={true}
            onChange={() => undefined}
          />
        </FormRow>

        <FormRow>
          <FormLabel name="authenticationRequired">{translate('AuthenticationRequired')}</FormLabel>
          <FormInputHelpText text={translate('AuthenticationRequiredHelpText')} />
          {fromEnvironment('authenticationRequired') ? (
            <FormInputHelpText text="Set by XG__AUTH__REQUIRED in the environment" />
          ) : null}
          <SelectInput
            id="authenticationRequired"
            name="authenticationRequired"
            value={required}
            values={AUTHENTICATION_REQUIRED}
            isDisabled={fromEnvironment('authenticationRequired')}
            onChange={edit(setRequired)}
          />
        </FormRow>

        <FormRow>
          <FormLabel name="username" hasError={showErrors && (isUsernameMissing || !!usernameProblem)}>
            {translate('Username')}
          </FormLabel>
          <FormInputHelpText
            text={
              showErrors && isUsernameMissing
                ? translate('AuthenticationRequiredUsernameHelpTextWarning')
                : showErrors
                  ? usernameProblem
                  : undefined
            }
            isWarning={true}
          />
          {fromEnvironment('username') ? <FormInputHelpText text="Set by XG__AUTH__USERNAME in the environment" /> : null}
          <TextInput
            id="username"
            name="username"
            value={username}
            autoComplete="username"
            readOnly={passwordSaved || fromEnvironment('username')}
            hasError={!passwordSaved && showErrors && (isUsernameMissing || !!usernameProblem)}
            onChange={edit(setUsername)}
          />
        </FormRow>

        <FormRow>
          <FormLabel name="password" hasError={showErrors && (isPasswordMissing || isDefault)}>
            {translate('Password')}
          </FormLabel>
          <FormInputHelpText
            text={
              showErrors && isDefault
                ? 'Not the password every XG starts with'
                : showErrors && isPasswordMissing
                  ? translate('AuthenticationRequiredPasswordHelpTextWarning')
                  : undefined
            }
            isWarning={true}
          />
          <PasswordInput
            id="password"
            name="password"
            value={password}
            autoComplete="new-password"
            autoFocus={true}
            readOnly={passwordSaved}
            hasError={!passwordSaved && showErrors && (isPasswordMissing || isDefault)}
            onChange={edit(setPassword)}
          />
        </FormRow>

        <FormRow>
          <FormLabel name="passwordConfirmation" hasError={showErrors && isMismatch}>
            {translate('PasswordConfirmation')}
          </FormLabel>
          <FormInputHelpText
            text={showErrors && isMismatch ? translate('AuthenticationRequiredPasswordConfirmationHelpTextWarning') : undefined}
            isWarning={true}
          />
          <PasswordInput
            id="passwordConfirmation"
            name="passwordConfirmation"
            value={confirmation}
            autoComplete="new-password"
            readOnly={passwordSaved}
            hasError={!passwordSaved && showErrors && isMismatch}
            onChange={edit(setConfirmation)}
          />
        </FormRow>

        <FormRow>
          <FormLabel name="allowedHosts">{translate('AllowedHosts')}</FormLabel>
          <FormInputHelpText text={translate('AllowedHostsHelpText')} />
          {fromEnvironment('allowedHosts') ? (
            <FormInputHelpText text="Set by XG__SERVER__ALLOWEDHOSTS in the environment" />
          ) : null}
          <TextInput
            id="allowedHosts"
            name="allowedHosts"
            value={allowedHosts}
            readOnly={fromEnvironment('allowedHosts')}
            onChange={edit(setAllowedHosts)}
          />
        </FormRow>

        {confirmChanges ? (
          <Alert kind={kinds.DANGER}>
            <p>Saving these settings will:</p>
            <ul>
              {confirmChanges.map((line) => (
                <li key={line}>{line}</li>
              ))}
            </ul>
          </Alert>
        ) : null}

        {error ? <Alert kind={kinds.DANGER}>{error}</Alert> : null}
      </ModalBody>

      <ModalFooter>
        <SpinnerButton kind={kinds.PRIMARY} isSpinning={isSaving} onPress={handleSavePress}>
          {confirmChanges ? 'Save Anyway' : translate('Save')}
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

interface AuthenticationRequiredModalProps {
  isOpen: boolean;
}

// the settings only while it is open: a changed password never asks for them
function AuthenticationRequiredModalLoader({ onDone }: { onDone: () => void }) {
  const { data: config } = useConfig();

  return config ? (
    <AuthenticationRequiredModalContent config={config} onDone={onDone} />
  ) : (
    <ModalContent showCloseButton={false} onModalClose={onModalClose}>
      <ModalHeader>{translate('AuthenticationRequired')}</ModalHeader>
      <ModalBody>
        <LoadingIndicator />
      </ModalBody>
    </ModalContent>
  );
}

export default function AuthenticationRequiredModal({ isOpen }: AuthenticationRequiredModalProps) {
  // once open, it stays until its own save is done: the saved password alone already ends
  // passwordIsDefault, while the settings may still wait for a confirmation
  const [isShown, setIsShown] = useState(isOpen);

  useEffect(() => {
    if (isOpen) {
      setIsShown(true);
    }
  }, [isOpen]);

  return (
    <Modal size={sizes.MEDIUM} isOpen={isShown} closeOnBackgroundClick={false} onModalClose={onModalClose}>
      <AuthenticationRequiredModalLoader onDone={() => setIsShown(false)} />
    </Modal>
  );
}
