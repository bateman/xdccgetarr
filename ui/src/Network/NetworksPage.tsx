import React, { useState } from 'react';
import { useNetworkDefinitions, useServers } from 'Api/hooks';
import { NetworkDefinition, Server } from 'Api/types';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import { IconKind, IconName } from 'Components/Icon';
import Label from 'Components/Label';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageSectionContent from 'Components/Page/PageSectionContent';
import SectionHeading from 'Components/SectionHeading';
import AddCard from 'Components/SettingsCard/AddCard';
import SettingsCard from 'Components/SettingsCard/SettingsCard';
import settingsCardStyles from 'Components/SettingsCard/SettingsCard.module.css';
import SettingsCardStatus from 'Components/SettingsCard/SettingsCardStatus';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds, sizes } from 'Helpers/Props';
import settingsStyles from 'Settings/Settings.module.css';
import translate from 'Utilities/String/translate';
import AddServerModal from './AddServerModal';

const definitionColumns: Column[] = [
  { name: 'name', label: 'Network', isVisible: true },
  { name: 'host', label: 'Server', isVisible: true },
  { name: 'channels', label: 'Channels', isVisible: true },
  { name: 'search', label: 'Search', isVisible: true },
  { name: 'file', label: 'File', isVisible: true },
];

export function serverStatus(server: Server): {
  name: IconName;
  kind: IconKind;
  title: string;
} {
  if (!server.enabled) {
    return { name: icons.SUBTRACT, kind: kinds.DEFAULT, title: 'Disabled' };
  }

  if (server.connected) {
    return { name: icons.CHECK_CIRCLE, kind: kinds.SUCCESS, title: 'Connected' };
  }

  return {
    name: icons.WARNING,
    kind: kinds.WARNING,
    title: server.errorCode ? `Not connected: ${server.errorCode}` : 'Not connected',
  };
}

// A server as a download client card of Sonarr's settings; it opens the server's channels
function ServerCard({ server }: { server: Server }) {
  return (
    <SettingsCard
      name={server.name}
      aria-label={`Channels of ${server.name}`}
      to={`/networks/${encodeURIComponent(server.guid)}`}
    >
      <SettingsCardStatus
        dot={server.enabled ? 'active' : 'muted'}
        segments={[
          translate(server.enabled ? 'Enabled' : 'Disabled'),
          server.enabled ? serverStatus(server).title : null,
          `Port ${server.port}`,
        ]}
      />

      <div className={settingsCardStyles.labels}>
        <Label dot={false} kind={kinds.DEFAULT} size={sizes.MEDIUM}>
          {server.channelCount === 1 ? '1 channel' : `${server.channelCount} channels`}
        </Label>
      </div>
    </SettingsCard>
  );
}

function searchOf(definition: NetworkDefinition) {
  return [definition.xdccEu ? 'xdcc.eu' : '', definition.search ? 'asks the bots' : '']
    .filter(Boolean)
    .join(', ');
}

// What XG read from its networks folder at start; changed in the files only
function NetworkDefinitions() {
  const { data, error } = useNetworkDefinitions();

  if (error) {
    return <Alert kind={kinds.DANGER}>Unable to load network definitions</Alert>;
  }

  if (!data || data.length === 0) {
    return null;
  }

  return (
    <FieldSet
      legend="Network Definitions"
      caption={
        'Read from the networks folder at every start of XG, which adds their servers and ' +
        `channels again. NickServ password: ${data[0].hasNickServPassword ? 'set' : 'not set'}.`
      }
    >
      <Table columns={definitionColumns}>
        <TableBody>
          {data.map((definition) => (
            <TableRow key={definition.id}>
              <TableRowCell data-cell="name">{definition.name}</TableRowCell>
              <TableRowCell data-label="Server">
                {definition.host}:{definition.port}
                {definition.tls ? ' (TLS)' : ''}
              </TableRowCell>
              <TableRowCell data-label="Channels">{definition.channels.join(' ')}</TableRowCell>
              <TableRowCell data-label="Search">{searchOf(definition)}</TableRowCell>
              <TableRowCell data-label="File">{definition.file}</TableRowCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </FieldSet>
  );
}

function NetworksPage() {
  const { data, isFetching, isFetched, error } = useServers();
  const [isAddModalOpen, setIsAddModalOpen] = useState(false);

  return (
    <PageContent title="Networks">
      <PageContentBody>
        <div className={settingsStyles.section}>
          <PageHeading scope="XDCC" title="Networks" />

          <div className={settingsStyles.pageSection}>
            <SectionHeading
              title="Servers"
              description="The IRC networks XG connects to; a server opens its channels."
            />

            <PageSectionContent
              errorMessage="Unable to load servers"
              error={error}
              isFetching={isFetching}
              isPopulated={isFetched}
            >
              <div className={settingsCardStyles.grid}>
                {(data ?? []).map((server) => (
                  <ServerCard key={server.guid} server={server} />
                ))}

                <AddCard label="Add Server" onPress={() => setIsAddModalOpen(true)} />
              </div>

              <AddServerModal isOpen={isAddModalOpen} onModalClose={() => setIsAddModalOpen(false)} />
            </PageSectionContent>
          </div>

          <NetworkDefinitions />
        </div>
      </PageContentBody>
    </PageContent>
  );
}

export default NetworksPage;
