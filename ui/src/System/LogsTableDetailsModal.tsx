// From Sonarr's System/Events/LogsTableDetailsModal.tsx (GPL-3.0-or-later), modified for
// XDCCGetarr on 2026-12-21: the second block is the Reason XG logged for a failure, where
// Sonarr shows the Exception.
import React from 'react';
import Button from 'Components/Link/Button';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import Scroller from 'Components/Scroller/Scroller';
import { scrollDirections } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import styles from './LogsTableDetailsModal.module.css';

interface LogsTableDetailsModalProps {
  isOpen: boolean;
  message: string;
  reason?: string | null;
  onModalClose: () => void;
}

function LogsTableDetailsModal({
  isOpen,
  message,
  reason,
  onModalClose,
}: LogsTableDetailsModalProps) {
  return (
    <Modal isOpen={isOpen} onModalClose={onModalClose}>
      <ModalContent onModalClose={onModalClose}>
        <ModalHeader>{translate('Details')}</ModalHeader>

        <ModalBody>
          <div>{translate('Message')}</div>

          <Scroller
            className={styles.detailsText}
            scrollDirection={scrollDirections.HORIZONTAL}
          >
            {message}
          </Scroller>

          {reason ? (
            <div>
              <div>{translate('Reason')}</div>
              <Scroller
                className={styles.detailsText}
                scrollDirection={scrollDirections.HORIZONTAL}
              >
                {reason}
              </Scroller>
            </div>
          ) : null}
        </ModalBody>

        <ModalFooter>
          <Button onPress={onModalClose}>{translate('Close')}</Button>
        </ModalFooter>
      </ModalContent>
    </Modal>
  );
}

export default LogsTableDetailsModal;
