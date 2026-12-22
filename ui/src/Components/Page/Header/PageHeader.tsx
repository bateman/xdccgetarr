// Based on Sonarr's Components/Page/Header/PageHeader.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-19: no search box, no tools menu, a logout button.
// modified for XDCCGetarr on 2026-12-20: the logout button is a chip like Sonarr's menu buttons.
// modified for XDCCGetarr on 2026-12-20: the logo before the name, in one colour, the header's.
// modified for XDCCGetarr on 2026-12-20: the instance name.
// modified for XDCCGetarr on 2026-12-20: no logout without the login page.
// modified for XDCCGetarr on 2026-12-21: the keyboard shortcuts modal, on ? and on a keyboard button (no actions menu).
// modified for XDCCGetarr on 2026-12-22: the menu button before the logo.
import React, { useCallback, useEffect, useState } from 'react';
import { useAuth, useLogout } from 'Api/hooks';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import Logo from 'Components/Page/Logo';
import useKeyboardShortcuts from 'Helpers/Hooks/useKeyboardShortcuts';
import { icons } from 'Helpers/Props';
import { INSTANCE_NAME } from 'Utilities/instance';
import translate from 'Utilities/String/translate';
import KeyboardShortcutsModal from './KeyboardShortcutsModal';
import styles from './PageHeader.module.css';

interface PageHeaderProps {
  onSidebarToggle: () => void;
}

function PageHeader({ onSidebarToggle }: PageHeaderProps) {
  const logout = useLogout();
  const { data: auth } = useAuth();
  // as Sonarr: a logout for the login page only, not for Basic, External or a trusted network
  const canLogOut = (auth?.authenticationMethod ?? 'forms') === 'forms' && auth?.loginRequired !== false;

  const [isKeyboardShortcutsModalOpen, setIsKeyboardShortcutsModalOpen] =
    useState(false);

  const { bindShortcut, unbindShortcut } = useKeyboardShortcuts();

  const handleOpenKeyboardShortcutsModal = useCallback(() => {
    setIsKeyboardShortcutsModalOpen(true);
  }, []);

  const handleKeyboardShortcutsModalClose = useCallback(() => {
    setIsKeyboardShortcutsModalOpen(false);
  }, []);

  useEffect(() => {
    bindShortcut(
      'openKeyboardShortcutsModal',
      handleOpenKeyboardShortcutsModal
    );

    return () => {
      unbindShortcut('openKeyboardShortcutsModal');
    };
  }, [handleOpenKeyboardShortcutsModal, bindShortcut, unbindShortcut]);

  return (
    <div className={styles.header}>
      <div className={styles.sidebarToggleContainer}>
        <IconButton
          id="sidebar-toggle-button"
          className={styles.sidebarToggle}
          name={icons.NAVBAR_COLLAPSE}
          aria-label="Menu"
          onPress={onSidebarToggle}
        />
      </div>

      <div className={styles.logoContainer}>
        <Link className={styles.logoLink} to="/" aria-label="Home">
          <Logo className={styles.logo} mono={true} />
          <span className={styles.brandName}>{INSTANCE_NAME}</span>
        </Link>
      </div>

      <div className={styles.right}>
        <IconButton
          className={styles.menuButton}
          name={icons.KEYBOARD}
          aria-label={translate('KeyboardShortcuts')}
          title={translate('KeyboardShortcuts')}
          onPress={handleOpenKeyboardShortcutsModal}
        />

        {canLogOut ? (
          <IconButton
            className={styles.menuButton}
            name={icons.LOGOUT}
            aria-label="Log out"
            title="Log out"
            onPress={() => logout.mutate()}
          />
        ) : null}
      </div>

      <KeyboardShortcutsModal
        isOpen={isKeyboardShortcutsModalOpen}
        onModalClose={handleKeyboardShortcutsModalClose}
      />
    </div>
  );
}

export default PageHeader;
