import React, { FormEvent, useState } from 'react';
import { useParams } from 'react-router-dom';
import { useAddChannel, useChannels, useDeleteChannel, useServers, useUpdateChannel } from 'Api/hooks';
import { Channel } from 'Api/types';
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
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import { serverStatus } from './NetworksPage';
import styles from './NetworksPage.module.css';

const columns: Column[] = [
  { name: 'status', label: '', isVisible: true },
  { name: 'name', label: 'Channel', isVisible: true },
  { name: 'userCount', label: 'Users', isVisible: true },
  { name: 'botCount', label: 'Bots', isVisible: true },
  { name: 'topic', label: 'Topic', isVisible: true },
  { name: 'askForVersion', label: 'Ask versions', isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

// The IRC numerics a server refuses a join with, as XG keeps them (XdccClient)
const JOIN_ERRORS: Record<number, string> = {
  405: 'too many channels',
  451: 'not registered yet',
  471: 'the channel is full',
  473: 'invite only',
  474: 'banned',
  477: 'needs a registered nick',
  485: 'needs special rights',
};

function channelStatus(channel: Channel): {
  name: IconName;
  kind: IconKind;
  title: string;
} {
  if (!channel.enabled) {
    return { name: icons.SUBTRACT, kind: kinds.DEFAULT, title: 'Disabled' };
  }

  if (channel.connected) {
    return { name: icons.CHECK_CIRCLE, kind: kinds.SUCCESS, title: 'Joined' };
  }

  if (channel.errorCode) {
    return {
      name: icons.DANGER,
      kind: kinds.DANGER,
      title: `Not joined: ${JOIN_ERRORS[channel.errorCode] ?? `IRC error ${channel.errorCode}`}`,
    };
  }

  return { name: icons.WARNING, kind: kinds.WARNING, title: 'Not joined' };
}

function ChannelsPage() {
  const { serverGuid = '' } = useParams();
  const servers = useServers();
  const { data, isLoading, error } = useChannels(serverGuid);
  const add = useAddChannel();
  const update = useUpdateChannel();
  const remove = useDeleteChannel();
  const [name, setName] = useState('');
  const [toDelete, setToDelete] = useState<Channel | null>(null);

  const server = servers.data?.find((s) => s.guid === serverGuid);
  const status = server ? serverStatus(server) : null;
  const isSaving = update.isPending || remove.isPending;
  const changeError = update.error ?? remove.error;

  const handleAdd = (event: FormEvent) => {
    event.preventDefault();

    if (name.trim()) {
      add.mutate({ serverGuid, name: name.trim() }, { onSuccess: () => setName('') });
    }
  };

  return (
    <PageContent title={server?.name ?? 'Channels'}>
      <PageContentBody>
        <PageHeading
          scope="Networks"
          title={server ? `${server.name}:${server.port}` : 'Channels'}
          meta={
            status ? (
              <>
                <Icon name={status.name} kind={status.kind} />
                {status.title}
              </>
            ) : undefined
          }
        />

        <div className={styles.back}>
          <Link to="/networks">All servers</Link>
        </div>

        <form className={styles.addForm} onSubmit={handleAdd}>
          <input
            className={styles.nameInput}
            type="text"
            placeholder="Channel, e.g. #example"
            aria-label="Name of the new channel"
            maxLength={200}
            value={name}
            onChange={(event) => setName(event.target.value)}
          />
          <Button kind={kinds.PRIMARY} type="submit" isDisabled={!name.trim() || add.isPending}>
            Add channel
          </Button>
        </form>

        {isLoading ? <LoadingIndicator /> : null}
        {error ? <Alert kind={kinds.DANGER}>Could not load the channels: {error.message}</Alert> : null}
        {add.error ? <Alert kind={kinds.DANGER}>Could not add the channel: {add.error.message}</Alert> : null}
        {changeError ? (
          <Alert kind={kinds.DANGER}>Could not change the channel: {changeError.message}</Alert>
        ) : null}
        {data && data.length === 0 ? <div className={styles.muted}>No channel yet.</div> : null}
        {data && data.length > 0 ? (
          <Table columns={columns}>
            <TableBody>
              {data.map((channel) => {
                const channelState = channelStatus(channel);

                return (
                  <TableRow key={channel.guid}>
                    <TableRowCell>
                      <Icon name={channelState.name} kind={channelState.kind} title={channelState.title} />
                    </TableRowCell>
                    <TableRowCell data-cell="name">{channel.name}</TableRowCell>
                    <TableRowCell data-label="Users">{channel.userCount}</TableRowCell>
                    <TableRowCell data-label="Bots">{channel.botCount}</TableRowCell>
                    <TableRowCell className={styles.topic} data-cell="wide">
                      {channel.topic}
                    </TableRowCell>
                    <TableRowCell data-label="Ask versions">
                      <IconButton
                        name={channel.askForVersion ? icons.CHECK_SQUARE : icons.SQUARE}
                        title={
                          channel.askForVersion
                            ? 'Asks the bots for their version: click to stop'
                            : 'Does not ask the bots for their version: click to ask'
                        }
                        isDisabled={isSaving}
                        onPress={() => update.mutate({ guid: channel.guid, askForVersion: !channel.askForVersion })}
                      />
                    </TableRowCell>
                    <TableRowCell data-cell="actions">
                      <IconButton
                        name={channel.enabled ? icons.CHECK_SQUARE : icons.SQUARE}
                        title={channel.enabled ? 'Enabled: click to disable' : 'Disabled: click to enable'}
                        isDisabled={isSaving}
                        onPress={() => update.mutate({ guid: channel.guid, enabled: !channel.enabled })}
                      />
                      <IconButton
                        name={icons.DELETE}
                        title="Delete"
                        isDisabled={isSaving}
                        onPress={() => setToDelete(channel)}
                      />
                    </TableRowCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        ) : null}
      </PageContentBody>

      <ConfirmModal
        isOpen={!!toDelete}
        kind={kinds.DANGER}
        title="Delete Channel"
        message={`Are you sure you want to leave and delete the channel '${toDelete?.name ?? ''}'?`}
        confirmLabel="Delete"
        onConfirm={() => {
          if (toDelete) {
            remove.mutate(toDelete.guid);
          }

          setToDelete(null);
        }}
        onCancel={() => setToDelete(null)}
      />
    </PageContent>
  );
}

export default ChannelsPage;
