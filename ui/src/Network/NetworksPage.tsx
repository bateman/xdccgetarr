import React, { FormEvent, useState } from 'react';
import {
  useAddServer,
  useDeleteServer,
  useNetworkDefinitions,
  useServers,
  useSetServerEnabled,
} from 'Api/hooks';
import { NetworkDefinition, Server } from 'Api/types';
import Alert from 'Components/Alert';
import Icon, { IconKind, IconName } from 'Components/Icon';
import Button from 'Components/Link/Button';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import SectionHeading from 'Components/SectionHeading';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import styles from './NetworksPage.module.css';

const columns: Column[] = [
  { name: 'status', label: '', isVisible: true },
  { name: 'name', label: 'Server', isVisible: true },
  { name: 'port', label: 'Port', isVisible: true },
  { name: 'channelCount', label: 'Channels', isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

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
    title: server.errorCode
      ? `Not connected: ${server.errorCode}`
      : 'Not connected',
  };
}

interface ServerRowProps {
  server: Server;
  isSaving: boolean;
  onToggle: (server: Server) => void;
  onDelete: (server: Server) => void;
}

function ServerRow({ server, isSaving, onToggle, onDelete }: ServerRowProps) {
  const status = serverStatus(server);

  return (
    <TableRow>
      <TableRowCell>
        <Icon name={status.name} kind={status.kind} title={status.title} />
      </TableRowCell>
      <TableRowCell data-cell="name">
        <Link to={`/networks/${encodeURIComponent(server.guid)}`}>{server.name}</Link>
      </TableRowCell>
      <TableRowCell data-label="Port">{server.port}</TableRowCell>
      <TableRowCell data-label="Channels">{server.channelCount}</TableRowCell>
      <TableRowCell data-cell="actions">
        <IconButton
          name={server.enabled ? icons.CHECK_SQUARE : icons.SQUARE}
          title={
            server.enabled
              ? 'Enabled: click to disable'
              : 'Disabled: click to enable'
          }
          isDisabled={isSaving}
          onPress={() => onToggle(server)}
        />
        <IconButton
          name={icons.DELETE}
          title="Delete"
          isDisabled={isSaving}
          onPress={() => onDelete(server)}
        />
      </TableRowCell>
    </TableRow>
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
    return <Alert kind={kinds.DANGER}>Could not load the network definitions: {error.message}</Alert>;
  }

  if (!data || data.length === 0) {
    return null;
  }

  return (
    <section className={styles.definitions}>
      <SectionHeading
        title="Network definitions"
        description={
          'Read from the networks folder at every start of XG, which adds their servers and ' +
          `channels again. NickServ password: ${data[0].hasNickServPassword ? 'set' : 'not set'}.`
        }
      />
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
    </section>
  );
}

function NetworksPage() {
  const { data, isLoading, error } = useServers();
  const setEnabled = useSetServerEnabled();
  const add = useAddServer();
  const remove = useDeleteServer();
  const [name, setName] = useState('');
  const [port, setPort] = useState('');
  const [toDelete, setToDelete] = useState<Server | null>(null);

  const handleToggle = (server: Server) =>
    setEnabled.mutate({ guid: server.guid, enabled: !server.enabled });

  const handleDeleteConfirmed = () => {
    if (toDelete) {
      remove.mutate(toDelete.guid);
    }

    setToDelete(null);
  };

  const handleAdd = (event: FormEvent) => {
    event.preventDefault();

    if (name.trim()) {
      add.mutate(
        { name: name.trim(), port: port.trim() ? Number(port) : undefined },
        {
          onSuccess: () => {
            setName('');
            setPort('');
          },
        }
      );
    }
  };

  return (
    <PageContent title="Networks">
      <PageContentBody>
        <PageHeading scope="XDCC" title="Networks" />

        <form className={styles.addForm} onSubmit={handleAdd}>
          <input
            className={styles.nameInput}
            type="text"
            placeholder="Server, e.g. irc.example.org or ircs://irc.example.org"
            aria-label="Server of the new network"
            maxLength={255}
            value={name}
            onChange={(event) => setName(event.target.value)}
          />
          <input
            className={styles.portInput}
            type="number"
            min={1}
            max={65535}
            placeholder={/^ircs:\/\//i.test(name.trim()) ? '6697' : '6667'}
            aria-label="Port"
            value={port}
            onChange={(event) => setPort(event.target.value)}
          />
          <Button kind={kinds.PRIMARY} type="submit" isDisabled={!name.trim() || add.isPending}>
            Add server
          </Button>
        </form>

        {isLoading ? <LoadingIndicator /> : null}
        {error ? (
          <Alert kind={kinds.DANGER}>
            Could not load the servers: {error.message}
          </Alert>
        ) : null}
        {setEnabled.error ? (
          <Alert kind={kinds.DANGER}>
            Could not change the server: {setEnabled.error.message}
          </Alert>
        ) : null}
        {add.error ? (
          <Alert kind={kinds.DANGER}>Could not add the server: {add.error.message}</Alert>
        ) : null}
        {remove.error ? (
          <Alert kind={kinds.DANGER}>Could not delete the server: {remove.error.message}</Alert>
        ) : null}
        {data && data.length === 0 ? <div className={styles.muted}>No server yet.</div> : null}
        {data && data.length > 0 ? (
          <Table columns={columns}>
            <TableBody>
              {data.map((server) => (
                <ServerRow
                  key={server.guid}
                  server={server}
                  isSaving={setEnabled.isPending || remove.isPending}
                  onToggle={handleToggle}
                  onDelete={setToDelete}
                />
              ))}
            </TableBody>
          </Table>
        ) : null}

        <NetworkDefinitions />
      </PageContentBody>

      <ConfirmModal
        isOpen={!!toDelete}
        kind={kinds.DANGER}
        title="Delete Server"
        message={`Are you sure you want to delete the server '${toDelete?.name ?? ''}' and its channels?`}
        confirmLabel="Delete"
        onConfirm={handleDeleteConfirmed}
        onCancel={() => setToDelete(null)}
      />
    </PageContent>
  );
}

export default NetworksPage;
