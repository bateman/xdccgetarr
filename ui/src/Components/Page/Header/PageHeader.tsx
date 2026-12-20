// Based on Sonarr's Components/Page/Header/PageHeader.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-19: no search box, no tools menu, a logout button.
// modified for XDCCGetarr on 2026-12-20: the logout button is a chip like Sonarr's menu buttons.
// modified for XDCCGetarr on 2026-12-20: the logo before the name, in one colour, the header's.
// modified for XDCCGetarr on 2026-12-20: the instance name.
// modified for XDCCGetarr on 2026-12-20: no logout without the login page.
import React from 'react';
import { useAuth, useLogout } from 'Api/hooks';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import Logo from 'Components/Page/Logo';
import { icons } from 'Helpers/Props';
import { INSTANCE_NAME } from 'Utilities/instance';
import styles from './PageHeader.module.css';

interface PageHeaderProps {
  onSidebarToggle: () => void;
}

function PageHeader({ onSidebarToggle }: PageHeaderProps) {
  const logout = useLogout();
  const { data: auth } = useAuth();
  // as Sonarr: a logout for the login page only, not for Basic, External or a trusted network
  const canLogOut = (auth?.authenticationMethod ?? 'forms') === 'forms' && auth?.loginRequired !== false;

  return (
    <div className={styles.header}>
      <div className={styles.logoContainer}>
        <Link className={styles.logoLink} to="/" aria-label="Home">
          <Logo className={styles.logo} mono={true} />
          <span className={styles.brandName}>{INSTANCE_NAME}</span>
        </Link>
      </div>

      <div className={styles.sidebarToggleContainer}>
        <IconButton
          id="sidebar-toggle-button"
          className={styles.sidebarToggle}
          name={icons.NAVBAR_COLLAPSE}
          aria-label="Menu"
          onPress={onSidebarToggle}
        />
      </div>

      <div className={styles.right}>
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
    </div>
  );
}

export default PageHeader;
