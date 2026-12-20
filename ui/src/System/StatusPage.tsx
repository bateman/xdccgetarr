// Based on Sonarr's System/Status/Status.tsx (GPL-3.0-or-later), modified for
// XDCCGetarr on 2026-12-20: the page XG already had, its sections now Sonarr's.
import React from 'react';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import About from './Status/About';
import DiskSpace from './Status/DiskSpace';
import Health from './Status/Health';
import MoreInfo from './Status/MoreInfo';

function StatusPage() {
  return (
    <PageContent title="Status">
      <PageContentBody>
        <PageHeading scope="System" title="Status" />
        <Health />
        <DiskSpace />
        <About />
        <MoreInfo />
      </PageContentBody>
    </PageContent>
  );
}

export default StatusPage;
