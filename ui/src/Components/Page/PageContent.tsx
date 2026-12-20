// Based on Sonarr's Components/Page/PageContent.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-19: fixed application name.
// modified for XDCCGetarr on 2026-12-20: the instance name of Settings › General › Host.
import React, { useEffect } from 'react';
import ErrorBoundary from 'Components/Error/ErrorBoundary';
import { INSTANCE_NAME } from 'Utilities/instance';
import PageContentError from './PageContentError';
import styles from './PageContent.module.css';

interface PageContentProps {
  className?: string;
  title: string;
  children: React.ReactNode;
}

const APP_NAME = INSTANCE_NAME;

export const MAIN_CONTENT_ID = 'main-content';

function PageContent({
  className = styles.content,
  title,
  children,
}: PageContentProps) {
  useEffect(() => {
    document.title = title
      ? `${title} - ${APP_NAME}`
      : APP_NAME;

    return () => {
      document.title = APP_NAME;
    };
  }, [title]);

  return (
    <ErrorBoundary errorComponent={PageContentError}>
      <main
        id={MAIN_CONTENT_ID}
        className={className}
        aria-label={title}
        tabIndex={-1}
      >
        {children}
      </main>
    </ErrorBoundary>
  );
}

export default PageContent;
