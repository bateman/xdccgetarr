// The password of a backup's download, as RestoreBackupModal asks it: a backup holds the API
// keys and xg.config with the web and IRC passwords, so XG asks for the web password every time,
// also where the login is skipped. The zip comes with the password in a header, never in the URL.
import React, { useCallback, useState } from 'react';
import { useDownloadBackup } from 'Api/hooks';
import { Backup } from 'Api/types';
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
import { kinds } from 'Helpers/Props';
import styles from './RestoreBackupModal.module.css';

function save(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = name;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

interface DownloadBackupModalProps {
  isOpen: boolean;
  backup: Backup;
  onModalClose: () => void;
}

function DownloadBackupModalContent({ backup, onModalClose }: Omit<DownloadBackupModalProps, 'isOpen'>) {
  const download = useDownloadBackup();
  const [password, setPassword] = useState('');

  const handleDownloadPress = useCallback(() => {
    download.mutate(
      { path: backup.path, password },
      {
        onSuccess: (blob) => {
          save(blob, backup.name);
          onModalClose();
        },
      }
    );
  }, [download, backup, password, onModalClose]);

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>Download Backup</ModalHeader>

      <ModalBody>
        Would you like to download the backup &apos;{backup.name}&apos;?

        <div className={styles.password}>
          <FormRow>
            <FormLabel name="downloadPassword">Password</FormLabel>
            <FormInputHelpText text="XG's web password: a backup holds the API keys and the passwords, so it asks for it every time, also where the login is skipped" />
            <TextInput
              id="downloadPassword"
              name="downloadPassword"
              type="password"
              autoComplete="current-password"
              value={password}
              onChange={({ value }) => {
                if (download.isError) {
                  download.reset();
                }
                setPassword(value);
              }}
            />
          </FormRow>
        </div>

        {download.error ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {download.error.message}
          </Alert>
        ) : null}
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>Cancel</Button>

        <SpinnerButton kind={kinds.PRIMARY} isDisabled={!password || download.isPending} isSpinning={download.isPending} onPress={handleDownloadPress}>
          Download
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

function DownloadBackupModal({ isOpen, onModalClose, ...otherProps }: DownloadBackupModalProps) {
  return (
    <Modal isOpen={isOpen} onModalClose={onModalClose}>
      <DownloadBackupModalContent {...otherProps} onModalClose={onModalClose} />
    </Modal>
  );
}

export default DownloadBackupModal;
