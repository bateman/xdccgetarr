import React, { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import {
  useChannels,
  useDeleteChannel,
  useDeleteServer,
  useServers,
  useSetServerEnabled,
  useUpdateChannel,
} from 'Api/hooks';
import { Channel } from 'Api/types';
import Alert from 'Components/Alert';
import Icon, { IconKind, IconName } from 'Components/Icon';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import settingsStyles from 'Settings/Settings.module.css';
import EditChannelModal from './EditChannelModal';
import ChannelBotsModal from './ChannelBotsModal';
import { serverStatus } from './NetworksPage';
import styles from './NetworksPage.module.css';

const columns: Column[] = [
  { name: 'status', label: '', isVisible: true },
  { name: 'name', label: 'Channel', isVisible: true },
  { name: 'userCount', label: 'Users', isVisible: true },
  { name: 'botCount', label: 'Bots', isVisible: true },
  { name: 'topic', label: 'Topic', isVisible: true },
  { name: 'askForVersion', label: 'Ask Versions', isVisible: true },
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
  const navigate = useNavigate();
  const servers = useServers();
  const { data, isLoading, error } = useChannels(serverGuid);
  const update = useUpdateChannel();
  const remove = useDeleteChannel();
  const setServerEnabled = useSetServerEnabled();
  const removeServer = useDeleteServer();
  const [isAddModalOpen, setIsAddModalOpen] = useState(false);
  const [toDelete, setToDelete] = useState<Channel | null>(null);
  const [botsOf, setBotsOf] = useState<Channel | null>(null);
  const [toEdit, setToEdit] = useState<Channel | null>(null);
  const [isDeleteServerModalOpen, setIsDeleteServerModalOpen] = useState(false);

  const server = servers.data?.find((s) => s.guid === serverGuid);
  const status = server ? serverStatus(server) : null;
  const isSaving = update.isPending || remove.isPending;
  const changeError = update.error ?? remove.error;
  const serverError = setServerEnabled.error ?? removeServer.error;

  const handleDeleteServerConfirmed = () => {
    setIsDeleteServerModalOpen(false);
    removeServer.mutate(serverGuid, { onSuccess: () => navigate('/networks') });
  };

  return (
    <PageContent title={server?.name ?? 'Channels'}>
      <PageToolbar>
        <ToolbarItem
          id="enable"
          priority={1}
          groupId="left"
          label={server?.enabled === false ? 'Enable Server' : 'Disable Server'}
          iconName={icons.SHUTDOWN}
          isSpinning={setServerEnabled.isPending}
          isDisabled={!server}
          onPress={() => server && setServerEnabled.mutate({ guid: server.guid, enabled: !server.enabled })}
        />

        <ToolbarItem
          id="delete"
          priority={1}
          groupId="left"
          label="Delete"
          iconName={icons.DELETE}
          isSpinning={removeServer.isPending}
          isDisabled={!server}
          onPress={() => setIsDeleteServerModalOpen(true)}
        />
      </PageToolbar>

      <PageContentBody>
        <div className={settingsStyles.section}>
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

          {serverError ? (
            <Alert kind={kinds.DANGER}>Unable to change the server: {serverError.message}</Alert>
          ) : null}
          {isLoading ? <LoadingIndicator /> : null}
          {error ? <Alert kind={kinds.DANGER}>Unable to load channels</Alert> : null}
          {changeError ? (
            <Alert kind={kinds.DANGER}>Unable to change the channel: {changeError.message}</Alert>
          ) : null}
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
                      <TableRowCell data-label="Bots">
                        {/* the count opens the list of the bots */}
                        <Link
                          className={styles.botCount}
                          aria-label={`Bots of ${channel.name}`}
                          title={`Bots of ${channel.name}`}
                          onPress={() => setBotsOf(channel)}
                        >
                          {channel.botCount}
                        </Link>
                      </TableRowCell>
                      <TableRowCell className={styles.topic} data-cell="wide">
                        {channel.topic}
                      </TableRowCell>
                      <TableRowCell data-label="Ask Versions">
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
                          name={icons.EDIT}
                          title="Edit Channel"
                          aria-label={`Edit Channel, ${channel.name}`}
                          isDisabled={isSaving}
                          onPress={() => setToEdit(channel)}
                        />
                        <IconButton
                          name={icons.DELETE}
                          title="Delete Channel"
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

          {data ? (
            <Link className={settingsStyles.addRow} onPress={() => setIsAddModalOpen(true)}>
              <Icon name={icons.ADD} size={12} />
              Add Channel
            </Link>
          ) : null}
        </div>
      </PageContentBody>

      {botsOf ? <ChannelBotsModal isOpen={true} channel={botsOf} onModalClose={() => setBotsOf(null)} /> : null}

      <EditChannelModal
        isOpen={isAddModalOpen}
        serverGuid={serverGuid}
        serverName={server?.name}
        onModalClose={() => setIsAddModalOpen(false)}
      />

      {toEdit ? (
        <EditChannelModal
          isOpen={true}
          serverGuid={serverGuid}
          serverName={server?.name}
          channel={toEdit}
          onModalClose={() => setToEdit(null)}
        />
      ) : null}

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

      <ConfirmModal
        isOpen={isDeleteServerModalOpen}
        kind={kinds.DANGER}
        title="Delete Server"
        message={`Are you sure you want to delete the server '${server?.name ?? ''}' and its channels?`}
        confirmLabel="Delete"
        onConfirm={handleDeleteServerConfirmed}
        onCancel={() => setIsDeleteServerModalOpen(false)}
      />
    </PageContent>
  );
}

export default ChannelsPage;
