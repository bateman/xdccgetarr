/* modified for XDCCGetarr on 2026-12-20: no acceptConfirmModal shortcut (Sonarr's 'Enter' never matches mousetrap's 'enter'); the discard button has the focus, so Enter presses it. */
import React from 'react';
import Button from 'Components/Link/Button';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';

interface PendingChangesModalProps {
  className?: string;
  isOpen: boolean;
  isClosing?: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}

function PendingChangesModal({
  isOpen,
  isClosing = false,
  onConfirm,
  onCancel,
}: PendingChangesModalProps) {
  return (
    <Modal isOpen={isOpen} onModalClose={onCancel}>
      <ModalContent onModalClose={onCancel}>
        <ModalHeader>{translate('UnsavedChanges')}</ModalHeader>

        <ModalBody>
          {translate(
            isClosing ? 'PendingChangesCloseMessage' : 'PendingChangesMessage'
          )}
        </ModalBody>

        <ModalFooter>
          <Button kind={kinds.DEFAULT} onPress={onCancel}>
            {translate('PendingChangesStayReview')}
          </Button>

          <Button autoFocus={true} kind={kinds.DANGER} onPress={onConfirm}>
            {translate(
              isClosing
                ? 'PendingChangesDiscardChangesAndClose'
                : 'PendingChangesDiscardChanges'
            )}
          </Button>
        </ModalFooter>
      </ModalContent>
    </Modal>
  );
}

export default PendingChangesModal;
