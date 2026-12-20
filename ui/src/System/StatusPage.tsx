import React from 'react';
import { useSystemStatus } from 'Api/hooks';
import FieldSet from 'Components/FieldSet';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';
import styles from './StatusPage.module.css';

function StatusPage() {
  const { data, isLoading, error } = useSystemStatus();

  return (
    <PageContent title="Status">
      <PageContentBody>
        <PageHeading scope="System" title="Status" />

        {isLoading ? <LoadingIndicator /> : null}
        {error ? <div>Could not load the status: {error.message}</div> : null}
        {data ? (
          <FieldSet legend="About">
            <dl className={styles.list}>
              <dt>Version</dt>
              <dd>{data.version}</dd>
              {data.runtime ? (
                <>
                  <dt>Runtime</dt>
                  <dd>{data.runtime}</dd>
                </>
              ) : null}
              <dt>Started</dt>
              <dd>{new Date(data.startTime).toLocaleString()}</dd>
              <dt>Uptime</dt>
              <dd>{formatTimeSpan(data.uptimeSeconds)}</dd>
            </dl>
          </FieldSet>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default StatusPage;
