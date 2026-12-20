/* modified for XDCCGetarr on 2026-12-20: useBlocker from react-router-dom, the package XDCCGetarr depends on;
   a navigation blocked while a save was running goes on once that save leaves nothing pending. */
import { useCallback, useEffect, useState } from 'react';
import { useBlocker } from 'react-router-dom';
import useBeforeUnload from './useBeforeUnload';

interface UseUnsavedChangesOptions {
  hasUnsavedChanges: boolean;
  onDiscard?: () => void;
}

function useUnsavedChanges({
  hasUnsavedChanges,
  onDiscard,
}: UseUnsavedChangesOptions) {
  const blocker = useBlocker(hasUnsavedChanges);
  const [isClosePending, setIsClosePending] = useState(false);
  useBeforeUnload(hasUnsavedChanges);

  // Save, then a click away before the answer: nothing is left to discard once it is saved
  useEffect(() => {
    if (!hasUnsavedChanges && blocker.state === 'blocked') {
      blocker.proceed();
    }
  }, [hasUnsavedChanges, blocker]);

  const handleClose = useCallback(() => {
    if (hasUnsavedChanges) {
      setIsClosePending(true);
    } else {
      onDiscard?.();
    }
  }, [hasUnsavedChanges, onDiscard]);

  const handleConfirm = useCallback(() => {
    if (blocker.state === 'blocked') {
      blocker.proceed();
      onDiscard?.();
    } else if (isClosePending) {
      onDiscard?.();
    }

    setIsClosePending(false);
  }, [blocker, isClosePending, onDiscard]);

  const handleCancel = useCallback(() => {
    blocker.reset?.();
    setIsClosePending(false);
  }, [blocker]);

  return {
    onClose: handleClose,
    pendingChangesModalProps: {
      isOpen: blocker.state === 'blocked' || isClosePending,
      isClosing: isClosePending && blocker.state !== 'blocked',
      onConfirm: handleConfirm,
      onCancel: handleCancel,
    },
  };
}

export default useUnsavedChanges;
