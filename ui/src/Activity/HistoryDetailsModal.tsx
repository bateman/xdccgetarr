/* modified for XDCCGetarr on 2026-12-20: no Mark as Failed (XG has no grabbed state to fail), the header by the job's state. */
import React from 'react';
import { HistoryItem } from 'Api/types';
import Button from 'Components/Link/Button';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import translate from 'Utilities/String/translate';
import HistoryDetails from './HistoryDetails';

function getHeaderTitle(status: HistoryItem['status']) {
  switch (status) {
    case 'completed':
      return 'Download Completed';
    case 'failed':
      return 'Download Failed';
    default:
      return 'Downloading';
  }
}

interface HistoryDetailsModalProps {
  isOpen: boolean;
  item: HistoryItem;
  onModalClose: () => void;
}

function HistoryDetailsModal(props: HistoryDetailsModalProps) {
  const { isOpen, item, onModalClose } = props;

  return (
    <Modal isOpen={isOpen} onModalClose={onModalClose}>
      <ModalContent onModalClose={onModalClose}>
        <ModalHeader>{getHeaderTitle(item.status)}</ModalHeader>

        <ModalBody>
          <HistoryDetails item={item} />
        </ModalBody>

        <ModalFooter>
          <Button onPress={onModalClose}>{translate('Close')}</Button>
        </ModalFooter>
      </ModalContent>
    </Modal>
  );
}

export default HistoryDetailsModal;
