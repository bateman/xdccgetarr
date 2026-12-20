/* modified for XDCCGetarr on 2026-12-20: the error of a query of TanStack Query. */
import React from 'react';
import Alert from 'Components/Alert';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import { kinds } from 'Helpers/Props';
import styles from './PageSectionContent.module.css';

interface PageSectionContentProps {
  isFetching: boolean;
  isPopulated: boolean;
  error?: Error | null;
  errorMessage: string;
  children: React.ReactNode;
}

function PageSectionContent({
  isFetching,
  isPopulated,
  error,
  errorMessage,
  children,
}: PageSectionContentProps) {
  if (isFetching && !isPopulated) {
    return <LoadingIndicator />;
  }

  if (!isFetching && !!error) {
    return <Alert kind={kinds.DANGER}>{errorMessage}</Alert>;
  }

  if (isPopulated && !error) {
    return <div className={styles.content}>{children}</div>;
  }

  return null;
}

export default PageSectionContent;
