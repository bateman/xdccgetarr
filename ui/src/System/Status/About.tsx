// Based on Sonarr's System/Status/About/About.tsx (GPL-3.0-or-later), modified for
// XDCCGetarr on 2026-12-20: what XG reports (version, runtime, uptime) instead of
// Sonarr's package, database and folders, and its load error as an alert.
import React from 'react';
import { useSystemStatus } from 'Api/hooks';
import Alert from 'Components/Alert';
import DescriptionList from 'Components/DescriptionList/DescriptionList';
import DescriptionListItem from 'Components/DescriptionList/DescriptionListItem';
import FieldSet from 'Components/FieldSet';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import { kinds } from 'Helpers/Props';
import StartTime from './StartTime';
import styles from './About.module.css';

function About() {
  const { data, dataUpdatedAt, error, isLoading } = useSystemStatus();

  return (
    <FieldSet legend="About">
      {isLoading ? <LoadingIndicator /> : null}

      {error && !data ? (
        <Alert kind={kinds.DANGER}>Unable to load the status: {error.message}</Alert>
      ) : null}

      {data ? (
        <DescriptionList className={styles.descriptionList}>
          <DescriptionListItem title="Version" data={data.version} />

          {data.runtime ? <DescriptionListItem title="Runtime" data={data.runtime} /> : null}

          <DescriptionListItem
            title="Uptime"
            data={
              <StartTime
                startTime={data.startTime}
                uptimeSeconds={data.uptimeSeconds}
                updatedAt={dataUpdatedAt}
              />
            }
          />
        </DescriptionList>
      ) : null}
    </FieldSet>
  );
}

export default About;
