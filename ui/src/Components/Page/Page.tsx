// Based on Sonarr's Components/Page/Page.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-19: no app store, update or connection modals.
// modified for XDCCGetarr on 2026-12-20: the sidebar follows the window size as
// Sonarr's appStore (saveDimensions) has it, without reloading.
import React, { useCallback, useEffect, useState } from 'react';
import dimensions from 'Styles/Variables/dimensions';
import PageHeader from './Header/PageHeader';
import { MAIN_CONTENT_ID } from './PageContent';
import PageSidebar from './Sidebar/PageSidebar';
import styles from './Page.module.css';

interface PageProps {
  children: React.ReactNode;
}

// The sidebar part of Sonarr's getDimensions (App/appStore.ts)
function getSidebarDimensions() {
  const width = window.innerWidth;
  const height = window.innerHeight;
  const isTouch = window.matchMedia?.('(pointer: coarse)').matches ?? false;

  return {
    isSidebarCollapsible: width <= dimensions.breakpointSmall || isTouch,
    isSidebarOverlay:
      width <= dimensions.breakpointSmall ||
      (isTouch && height <= dimensions.sidebarOverlayMaxHeight),
  };
}

function Page({ children }: PageProps) {
  const [{ isSidebarCollapsible, isSidebarOverlay }, setSidebarDimensions] =
    useState(getSidebarDimensions);
  const [isSidebarVisible, setIsSidebarVisible] = useState(
    !isSidebarOverlay
  );

  const handleResize = useCallback(() => {
    const next = getSidebarDimensions();

    // the same values keep the same state: no render while resizing
    setSidebarDimensions((current) =>
      current.isSidebarCollapsible === next.isSidebarCollapsible &&
      current.isSidebarOverlay === next.isSidebarOverlay
        ? current
        : next
    );
  }, []);

  useEffect(() => {
    window.addEventListener('resize', handleResize);

    return () => {
      window.removeEventListener('resize', handleResize);
    };
  }, [handleResize]);

  // as saveDimensions: entering or leaving the overlay shows or hides the sidebar
  useEffect(() => {
    setIsSidebarVisible(!isSidebarOverlay);
  }, [isSidebarOverlay]);

  const handleSidebarToggle = useCallback(() => {
    setIsSidebarVisible((visible) => !visible);
  }, []);

  return (
    <div className={styles.page}>
      <a className={styles.skipLink} href={`#${MAIN_CONTENT_ID}`}>
        Skip to main content
      </a>

      <PageHeader onSidebarToggle={handleSidebarToggle} />

      <div className={styles.main}>
        <PageSidebar
          isSidebarVisible={isSidebarVisible}
          isSidebarOverlay={isSidebarOverlay}
          isSidebarCollapsible={isSidebarCollapsible}
          onSidebarVisibleChange={setIsSidebarVisible}
        />

        {children}
      </div>
    </div>
  );
}

export default Page;
