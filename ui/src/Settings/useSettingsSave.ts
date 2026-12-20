/* modified for XDCCGetarr on 2026-12-20: no mousetrap: Ctrl+S (Cmd+S on a Mac) is a keydown listener on the window, in the fields too, as Sonarr's global saveSettings shortcut. */
import { useEffect } from 'react';
import useUnsavedChanges from 'Helpers/Hooks/useUnsavedChanges';

interface UseSettingsSaveOptions {
  hasPendingChanges?: boolean;
  onSavePress?: () => void;
}

interface PendingChangesModalProps {
  isOpen: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}

interface UseSettingsSaveResult {
  pendingChangesModalProps: PendingChangesModalProps;
}

export default function useSettingsSave({
  hasPendingChanges = false,
  onSavePress,
}: UseSettingsSaveOptions): UseSettingsSaveResult {
  const { pendingChangesModalProps } = useUnsavedChanges({
    hasUnsavedChanges: hasPendingChanges,
  });

  useEffect(() => {
    if (!onSavePress) {
      return;
    }

    const handleKeyDown = (e: KeyboardEvent) => {
      if (
        (e.ctrlKey || e.metaKey) &&
        !e.altKey &&
        !e.shiftKey &&
        e.key.toLowerCase() === 's'
      ) {
        e.preventDefault();

        if (hasPendingChanges) {
          onSavePress();
        }
      }
    };

    window.addEventListener('keydown', handleKeyDown);

    return () => {
      window.removeEventListener('keydown', handleKeyDown);
    };
  }, [hasPendingChanges, onSavePress]);

  return {
    pendingChangesModalProps,
  };
}
