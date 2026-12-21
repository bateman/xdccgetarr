// Based on Sonarr's Components/Page/Sidebar/PageSidebar.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-19: XG's pages, no messages.
// modified for XDCCGetarr on 2026-12-20: Sonarr's overlay mode on phones (its header
// with the name and a close button, a click outside closes it, it slides), state
// from Page instead of the app store, the ref instead of findDOMNode, a fixed
// height for the scroller in the overlay only, the name closes it as the items do.
// modified for XDCCGetarr on 2026-12-20: Sonarr's status components, the health
// badge on System › Status, shown on System while its children are folded.
// modified for XDCCGetarr on 2026-12-20: the logo before the name in the overlay's header.
// modified for XDCCGetarr on 2026-12-20: System › Stats; System › Backup.
// modified for XDCCGetarr on 2026-12-20: the instance name in the overlay's header.
// modified for XDCCGetarr on 2026-12-21: System › Tasks.
import classNames from 'classnames';
import React, {
  Fragment,
  useCallback,
  useEffect,
  useMemo,
  useRef,
} from 'react';
import { useLocation } from 'react-router-dom';
import HealthStatus from 'System/Status/HealthStatus';
import { IconName } from 'Components/Icon';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import Logo from 'Components/Page/Logo';
import Scroller from 'Components/Scroller/Scroller';
import { icons } from 'Helpers/Props';
import dimensions from 'Styles/Variables/dimensions';
import translate from 'Utilities/String/translate';
import PageSidebarItem from './PageSidebarItem';
import { INSTANCE_NAME } from 'Utilities/instance';
import styles from './PageSidebar.module.css';

const SIDEBAR_WIDTH = dimensions.sidebarWidth;

interface SidebarItem {
  iconName: IconName;
  title: string;
  to: string;
  children?: { title: string; to: string; statusComponent?: React.ElementType }[];
}

interface SidebarGroup {
  label?: string;
  items: SidebarItem[];
}

export const GROUPS: SidebarGroup[] = [
  {
    label: 'XDCC',
    items: [
      { iconName: icons.SEARCH, title: 'Search', to: '/' },
      { iconName: icons.NETWORK, title: 'Networks', to: '/networks' },
    ],
  },
  {
    label: 'Activity',
    items: [
      { iconName: icons.DOWNLOAD, title: 'Queue', to: '/activity/queue' },
      { iconName: icons.HISTORY, title: 'History', to: '/activity/history' },
    ],
  },
  {
    items: [
      {
        iconName: icons.SETTINGS,
        title: 'Settings',
        to: '/settings',
        children: [
          { title: 'Downloads', to: '/settings/downloads' },
          { title: 'Connect', to: '/settings/connect' },
          { title: 'General', to: '/settings/general' },
          { title: 'UI', to: '/settings/ui' },
          { title: 'API Keys', to: '/settings/apikeys' },
        ],
      },
      {
        iconName: icons.SYSTEM,
        title: 'System',
        to: '/system/status',
        children: [
          { title: 'Status', to: '/system/status', statusComponent: HealthStatus },
          // Sonarr's order, then XG's Stats
          { title: 'Tasks', to: '/system/tasks' },
          { title: 'Backup', to: '/system/backup' },
          { title: 'Events', to: '/system/events' },
          { title: 'Log Files', to: '/system/logs/files' },
          { title: 'Stats', to: '/system/stats' },
        ],
      },
    ],
  },
];

function activeParentOf(pathname: string) {
  for (const group of GROUPS) {
    for (const item of group.items) {
      if (item.children?.some((child) => child.to === pathname)) {
        return item.to;
      }

      if (item.to !== '/' && pathname.startsWith(item.to)) {
        return item.to;
      }
    }
  }

  return '/';
}

interface PageSidebarProps {
  isSidebarVisible: boolean;
  isSidebarOverlay: boolean;
  isSidebarCollapsible: boolean;
  onSidebarVisibleChange: (isSidebarVisible: boolean) => void;
}

function PageSidebar({
  isSidebarVisible,
  isSidebarOverlay,
  isSidebarCollapsible,
  onSidebarVisibleChange,
}: PageSidebarProps) {
  const { pathname } = useLocation();
  const activeParent = activeParentOf(pathname);
  const sidebarRef = useRef<HTMLElement>(null);

  const handleWindowClick = useCallback(
    (event: MouseEvent) => {
      const sidebar = sidebarRef.current;
      const toggleButton = document.getElementById('sidebar-toggle-button');
      const target = event.target;

      if (!sidebar) {
        return;
      }

      if (
        target instanceof Node &&
        !sidebar.contains(target) &&
        !toggleButton?.contains(target) &&
        isSidebarVisible
      ) {
        event.preventDefault();
        event.stopPropagation();
        onSidebarVisibleChange(false);
      }
    },
    [isSidebarVisible, onSidebarVisibleChange]
  );

  const handleItemPress = useCallback(() => {
    if (isSidebarOverlay) {
      onSidebarVisibleChange(false);
    }
  }, [isSidebarOverlay, onSidebarVisibleChange]);

  const handleSidebarClosePress = useCallback(() => {
    onSidebarVisibleChange(false);
  }, [onSidebarVisibleChange]);

  useEffect(() => {
    if (isSidebarOverlay) {
      window.addEventListener('click', handleWindowClick, { capture: true });
    }

    return () => {
      window.removeEventListener('click', handleWindowClick, { capture: true });
    };
  }, [isSidebarOverlay, handleWindowClick]);

  const containerStyle = useMemo(() => {
    if (!isSidebarOverlay) {
      return undefined;
    }

    return {
      transform: `translateX(${isSidebarVisible ? 0 : SIDEBAR_WIDTH * -1}px)`,
    };
  }, [isSidebarOverlay, isSidebarVisible]);

  return (
    <nav
      ref={sidebarRef}
      className={classNames(
        styles.sidebarContainer,
        isSidebarCollapsible &&
          !isSidebarOverlay &&
          !isSidebarVisible &&
          styles.isCollapsed
      )}
      style={containerStyle}
      aria-label="Main navigation"
    >
      {isSidebarOverlay ? (
        <div className={styles.sidebarHeader}>
          <div className={styles.logoContainer}>
            <Link className={styles.logoLink} to="/" onPress={handleItemPress}>
              <Logo className={styles.logo} />
              <span className={styles.brandName}>{INSTANCE_NAME}</span>
            </Link>
          </div>

          <IconButton
            className={styles.sidebarCloseButton}
            name={icons.CLOSE}
            aria-label={translate('Close')}
            size={20}
            onPress={handleSidebarClosePress}
          />
        </div>
      ) : null}

      <Scroller
        className={styles.sidebar}
        scrollDirection="vertical"
        style={
          isSidebarOverlay
            ? { height: `calc(${window.innerHeight}px - var(--headerHeight))` }
            : undefined
        }
      >
        <div>
          {GROUPS.map((group, groupIndex) => (
            <Fragment key={`group-${groupIndex}`}>
              {!group.label && groupIndex > 0 ? (
                <div className={styles.divider} aria-hidden="true" />
              ) : null}

              {group.label ? (
                <span className={styles.groupLabel}>{group.label}</span>
              ) : null}

              {group.items.map((item) => {
                const hasActiveChild = !!item.children?.some(
                  (child) => child.to === pathname
                );
                const isActiveParent = activeParent === item.to;
                const childStatusComponent = item.children?.find(
                  (child) => !!child.statusComponent
                )?.statusComponent;

                return (
                  <PageSidebarItem
                    key={item.to}
                    iconName={item.iconName}
                    title={item.title}
                    to={item.to}
                    isActive={pathname === item.to && !hasActiveChild}
                    isActiveParent={isActiveParent}
                    isParentItem={!!item.children}
                    statusComponent={isActiveParent ? undefined : childStatusComponent}
                    onPress={handleItemPress}
                  >
                    {item.children && isActiveParent
                      ? item.children.map((child) => (
                          <PageSidebarItem
                            key={child.to}
                            title={child.title}
                            to={child.to}
                            isActive={pathname === child.to}
                            isChildItem={true}
                            statusComponent={child.statusComponent}
                            onPress={handleItemPress}
                          />
                        ))
                      : null}
                  </PageSidebarItem>
                );
              })}
            </Fragment>
          ))}
        </div>
      </Scroller>
    </nav>
  );
}

export default PageSidebar;
