// Based on Sonarr's Components/Page/Header/KeyboardShortcutsModalContent.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-21: the shortcuts of Helpers/Hooks/useKeyboardShortcuts (no Components/keyboardShortcuts);
// cmd or ctrl by the browser's platform, as mousetrap picks mod, not by the server's OS.
import React from 'react';
import Button from 'Components/Link/Button';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { Shortcut, shortcuts } from 'Helpers/Hooks/useKeyboardShortcuts';
import translate from 'Utilities/String/translate';
import styles from './KeyboardShortcutsModalContent.module.css';

function getShortcuts() {
  const allShortcuts: Shortcut[] = [];

  Object.values(shortcuts).forEach((shortcut) => {
    allShortcuts.push(shortcut);
  });

  return allShortcuts;
}

function getShortcutKey(combo: string, isOsx: boolean) {
  const comboMatch = combo.match(/(.+?)\+(.)/);

  if (!comboMatch) {
    return combo;
  }

  const modifier = comboMatch[1];
  const key = comboMatch[2];
  let osModifier = modifier;

  if (modifier === 'mod') {
    osModifier = isOsx ? 'cmd' : 'ctrl';
  }

  return `${osModifier} + ${key}`;
}

interface KeyboardShortcutsModalContentProps {
  onModalClose: () => void;
}

function KeyboardShortcutsModalContent({
  onModalClose,
}: KeyboardShortcutsModalContentProps) {
  const isOsx = /Mac|iPod|iPhone|iPad/.test(navigator.platform);
  const allShortcuts = getShortcuts();

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>{translate('KeyboardShortcuts')}</ModalHeader>

      <ModalBody>
        {allShortcuts.map((shortcut) => {
          return (
            <div key={shortcut.name} className={styles.shortcut}>
              <div className={styles.key}>
                {getShortcutKey(shortcut.key, isOsx)}
              </div>

              <div>{shortcut.name}</div>
            </div>
          );
        })}
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Close')}</Button>
      </ModalFooter>
    </ModalContent>
  );
}

export default KeyboardShortcutsModalContent;
