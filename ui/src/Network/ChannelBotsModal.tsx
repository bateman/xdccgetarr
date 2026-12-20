// The bots of a channel, in a details modal as Sonarr's (History's): what XG knows of
// each, and what the bot announced itself. Read again every few seconds while open.
import React from 'react';
import { useBots } from 'Api/hooks';
import { Bot, Channel } from 'Api/types';
import Alert from 'Components/Alert';
import Icon, { IconKind, IconName } from 'Components/Icon';
import Label from 'Components/Label';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import { icons, kinds } from 'Helpers/Props';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';
import { formatSpeed } from 'Utilities/Number/format';
import translate from 'Utilities/String/translate';
import styles from './ChannelBotsModal.module.css';

const columns: Column[] = [
  { name: 'status', label: '', isVisible: true },
  { name: 'name', label: 'Bot', isVisible: true },
  { name: 'state', label: 'Status', isVisible: true },
  { name: 'packetCount', label: 'Packets', isVisible: true },
  { name: 'slots', label: 'Slots', isVisible: true },
  { name: 'queue', label: 'Queue', isVisible: true },
  { name: 'infoSpeed', label: 'Bot Speed', isVisible: true },
  { name: 'lastContact', label: 'Last Contact', isVisible: true },
];

// as the old interface's bot icon: offline, downloading, queued, free slots or not
export function botStatus(bot: Bot): { name: IconName; kind: IconKind; text: string } {
  if (!bot.connected) {
    return bot.hasNetworkProblems
      ? { name: icons.DANGER, kind: kinds.DANGER, text: 'Offline, network problems' }
      : { name: icons.SUBTRACT, kind: kinds.DEFAULT, text: 'Offline' };
  }

  if (bot.state === 'active') {
    return { name: icons.DOWNLOADING, kind: kinds.PRIMARY, text: `Downloading ${formatSpeed(bot.speed)}`.trim() };
  }

  if (bot.state === 'waiting') {
    const time = formatTimeSpan(bot.queueTime);

    return {
      name: icons.PENDING,
      kind: kinds.WARNING,
      text: [bot.queuePosition > 0 ? `Queued #${bot.queuePosition}` : 'Queued', time].filter(Boolean).join(' · '),
    };
  }

  if (bot.infoSlotTotal > 0 && bot.infoSlotCurrent === 0) {
    return { name: icons.CHECK_CIRCLE, kind: kinds.WARNING, text: 'Online, no free slot' };
  }

  return { name: icons.CHECK_CIRCLE, kind: kinds.SUCCESS, text: 'Online' };
}

// "3 of 20": the bot's own numbers, nothing while it announced none
function ofTotal(current: number, total: number, suffix = '') {
  return total > 0 ? `${current} of ${total}${suffix}` : '';
}

function botSpeed(bot: Bot) {
  const record = formatSpeed(bot.infoSpeedMax);

  return [formatSpeed(bot.infoSpeedCurrent), record ? `record ${record}` : ''].filter(Boolean).join(' · ');
}

function BotRow({ bot }: { bot: Bot }) {
  const status = botStatus(bot);

  return (
    <TableRow>
      <TableRowCell className={styles.status}>
        <Icon name={status.name} kind={status.kind} title={status.text} />
      </TableRowCell>
      <TableRowCell data-cell="name">
        {bot.name}
        {bot.offersPassiveDccOnly ? (
          <Label className={styles.passive} kind={kinds.WARNING} title="XG cannot receive its passive DCC transfers">
            Passive DCC only
          </Label>
        ) : null}
        {bot.lastMessage ? (
          <div className={styles.lastMessage} title={bot.lastMessage}>
            {bot.lastMessage}
          </div>
        ) : null}
      </TableRowCell>
      <TableRowCell data-label="Status">{status.text}</TableRowCell>
      <TableRowCell data-label="Packets">{bot.packetCount}</TableRowCell>
      <TableRowCell data-label="Slots">{ofTotal(bot.infoSlotCurrent, bot.infoSlotTotal, ' free')}</TableRowCell>
      <TableRowCell data-label="Queue">{ofTotal(bot.infoQueueCurrent, bot.infoQueueTotal)}</TableRowCell>
      <TableRowCell data-label="Bot Speed">{botSpeed(bot)}</TableRowCell>
      <RelativeDateCell data-label="Last Contact" date={bot.lastContact} />
    </TableRow>
  );
}

interface ChannelBotsModalProps {
  isOpen: boolean;
  channel: Channel;
  onModalClose: () => void;
}

function ChannelBotsModal({ isOpen, channel, onModalClose }: ChannelBotsModalProps) {
  const { data, error, isPending } = useBots(channel.guid, isOpen);

  return (
    <Modal isOpen={isOpen} onModalClose={onModalClose}>
      <ModalContent onModalClose={onModalClose}>
        <ModalHeader subtitle={channel.name}>Bots</ModalHeader>

        <ModalBody>
          {isPending ? <LoadingIndicator /> : null}
          {error && !data ? <Alert kind={kinds.DANGER}>Unable to load the bots: {error.message}</Alert> : null}
          {data && data.length === 0 ? (
            <Alert kind={kinds.INFO}>No bot of this channel is known yet: XG lists a bot once it announces a packet</Alert>
          ) : null}
          {data && data.length > 0 ? (
            <Table columns={columns}>
              <TableBody>
                {data.map((bot) => (
                  <BotRow key={bot.guid} bot={bot} />
                ))}
              </TableBody>
            </Table>
          ) : null}
        </ModalBody>

        <ModalFooter>
          <Button onPress={onModalClose}>{translate('Close')}</Button>
        </ModalFooter>
      </ModalContent>
    </Modal>
  );
}

export default ChannelBotsModal;
