// Based on Sonarr's System/Backup/RestoreBackupModal(Content).tsx (GPL-3.0-or-later):
// the steps Restore, Restart and Reload. XG restarts by itself after a restore (it stops,
// and the container's restart policy starts it again): the modal asks for the status until
// XG has a new start time, or no longer knows the login (a new start makes a new salt, the
// cookie is gone), then reloads the page, which shows the login then.
import React, { useCallback, useEffect, useRef, useState } from 'react';
import { api, ApiError } from 'Api/client';
import { useRestoreBackup } from 'Api/hooks';
import { SystemStatus } from 'Api/types';
import Alert from 'Components/Alert';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import TextInput from 'Components/Form/TextInput';
import Icon, { IconProps } from 'Components/Icon';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { icons, kinds } from 'Helpers/Props';
import styles from './RestoreBackupModal.module.css';

const POLL_MS = 2000;

type Step = 'idle' | 'restoring' | 'restarting' | 'reloading';

function stepIcon(isExecuting: boolean, hasExecuted: boolean, error?: Error | null): IconProps {
  if (isExecuting) {
    return { name: icons.SPINNER, isSpinning: true };
  }
  if (hasExecuted) {
    return { name: icons.CHECK, kind: kinds.SUCCESS };
  }
  if (error) {
    return { name: icons.FATAL, kind: kinds.DANGER, title: error.message };
  }
  return { name: icons.PENDING };
}

interface RestoreBackupModalProps {
  isOpen: boolean;
  // a backup of the list; without one, a zip to upload
  id?: number;
  name?: string;
  onModalClose: () => void;
}

function RestoreBackupModalContent({ id, name, onModalClose }: Omit<RestoreBackupModalProps, 'isOpen'>) {
  const restore = useRestoreBackup();
  const [file, setFile] = useState<File | null>(null);
  const [password, setPassword] = useState('');
  const [step, setStep] = useState<Step>('idle');
  const [statusError, setStatusError] = useState<string | null>(null);
  const startTime = useRef<string | undefined>(undefined);

  const handleRestorePress = useCallback(async () => {
    // the start time before the restore: without it the restart could not be told
    setStatusError(null);
    try {
      startTime.current = (await api<SystemStatus>('GET', '/system/status')).startTime;
    } catch (error) {
      setStatusError(`XG did not answer, nothing was restored: ${(error as Error).message}`);
      return;
    }
    setStep('restoring');
    restore.mutate(id !== undefined ? { id, password } : { file: file!, password }, {
      onSuccess: () => setStep('restarting'),
      onError: () => setStep('idle'),
    });
  }, [id, file, restore]);

  // XG answers again with a new start time: it has restarted on the restored files
  useEffect(() => {
    if (step !== 'restarting') {
      return undefined;
    }
    const reload = () => {
      clearInterval(timer);
      setStep('reloading');
      window.location.reload();
    };
    const timer = setInterval(async () => {
      try {
        const status = await api<SystemStatus>('GET', '/system/status');
        if (status.startTime !== startTime.current) {
          reload();
        }
      } catch (error) {
        // the login of the XG before is gone: XG is back
        if (error instanceof ApiError && error.status === 401) {
          reload();
        }
        // anything else: XG is still down
      }
    }, POLL_MS);
    return () => clearInterval(timer);
  }, [step]);

  const isBusy = step !== 'idle';
  const isRestoreDisabled = (id === undefined && !file) || !password || isBusy;

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>Restore Backup</ModalHeader>

      <ModalBody>
        {id !== undefined && name ? (
          <>Would you like to restore the backup &apos;{name}&apos;?</>
        ) : (
          <input
            className={styles.file}
            type="file"
            name="path"
            accept=".zip,application/zip"
            aria-label="Backup to restore"
            disabled={isBusy}
            onChange={(event) => setFile(event.target.files?.[0] ?? null)}
          />
        )}

        <div className={styles.password}>
          <FormRow>
            <FormLabel name="restorePassword">Password</FormLabel>
            <FormInputHelpText text="XG's web password: a restore replaces the file handlers too, so it asks for it every time, also where the login is skipped" />
            <TextInput
              id="restorePassword"
              name="restorePassword"
              type="password"
              autoComplete="current-password"
              value={password}
              onChange={({ value }) => {
                if (restore.isError) {
                  restore.reset();
                }
                setPassword(value);
              }}
            />
          </FormRow>
        </div>

        {statusError ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {statusError}
          </Alert>
        ) : null}

        {restore.error ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {restore.error.message}
          </Alert>
        ) : null}

        <div className={styles.steps}>
          <div className={styles.step}>
            <div className={styles.stepState}>
              <Icon size={20} {...stepIcon(step === 'restoring', step === 'restarting' || step === 'reloading', restore.error)} />
            </div>
            <div>Restore</div>
          </div>

          <div className={styles.step}>
            <div className={styles.stepState}>
              <Icon size={20} {...stepIcon(step === 'restarting', step === 'reloading')} />
            </div>
            <div>Restart</div>
          </div>

          <div className={styles.step}>
            <div className={styles.stepState}>
              <Icon size={20} {...stepIcon(step === 'reloading', false)} />
            </div>
            <div>Reload</div>
          </div>
        </div>
      </ModalBody>

      <ModalFooter>
        <div className={styles.additionalInfo}>
          Note: XG will automatically restart and reload the UI during the restore process.
        </div>

        <Button onPress={onModalClose} isDisabled={step === 'restarting' || step === 'reloading'}>
          Cancel
        </Button>

        <SpinnerButton kind={kinds.WARNING} isDisabled={isRestoreDisabled} isSpinning={step === 'restoring'} onPress={handleRestorePress}>
          Restore
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

function RestoreBackupModal({ isOpen, onModalClose, ...otherProps }: RestoreBackupModalProps) {
  return (
    <Modal isOpen={isOpen} onModalClose={onModalClose}>
      <RestoreBackupModalContent {...otherProps} onModalClose={onModalClose} />
    </Modal>
  );
}

export default RestoreBackupModal;
