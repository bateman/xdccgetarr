// Based on Sonarr's System/Status/About/About.tsx (GPL-3.0-or-later), modified for
// XDCCGetarr on 2026-12-20: what XG reports (version, runtime, uptime) instead of
// Sonarr's package, database and folders, and its load error as an alert.
// Modified on 2026-12-21: Sonarr's rows back in its order (.NET, Docker, Database,
// Database Migration, AppData and Startup Directory); no Package Version (XG's image
// has no package info) and no Mode (XG always runs as a console process); Docker
// always shown, Yes or No, as the owner asked; the database migration is XG's store
// schema version.
import React from 'react';
import { useSystemStatus } from 'Api/hooks';
import Alert from 'Components/Alert';
import DescriptionList from 'Components/DescriptionList/DescriptionList';
import DescriptionListItem from 'Components/DescriptionList/DescriptionListItem';
import FieldSet from 'Components/FieldSet';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import { kinds } from 'Helpers/Props';
import titleCase from 'Utilities/String/titleCase';
import translate from 'Utilities/String/translate';
import StartTime from './StartTime';
import styles from './About.module.css';

function About() {
  const { data, dataUpdatedAt, error, isLoading } = useSystemStatus();

  return (
    <FieldSet legend={translate('About')}>
      {isLoading ? <LoadingIndicator /> : null}

      {error && !data ? (
        <Alert kind={kinds.DANGER}>Unable to load the status: {error.message}</Alert>
      ) : null}

      {data ? (
        <DescriptionList className={styles.descriptionList}>
          <DescriptionListItem title={translate('Version')} data={data.version} />

          {data.isNetCore ? (
            <DescriptionListItem
              title={translate('DotNetVersion')}
              data={`Yes (${data.runtimeVersion})`}
            />
          ) : null}

          <DescriptionListItem
            title={translate('Docker')}
            data={data.isContainerized ? translate('Yes') : translate('No')}
          />

          <DescriptionListItem
            title={translate('Database')}
            data={`${titleCase(data.databaseType)} ${data.databaseVersion}`}
          />

          <DescriptionListItem
            title={translate('DatabaseMigration')}
            data={data.migrationVersion}
          />

          <DescriptionListItem
            title={translate('AppDataDirectory')}
            data={data.appData?.replace(/(.)[\\/]$/, '$1')}
          />

          <DescriptionListItem
            title={translate('StartupDirectory')}
            data={data.startupPath}
          />

          <DescriptionListItem
            title={translate('Uptime')}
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
