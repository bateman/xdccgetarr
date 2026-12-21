// Based on Sonarr's System/Tasks/Queued/QueuedTaskRow.tsx and QueuedTaskRowNameCell.tsx
// (GPL-3.0-or-later), modified for XDCCGetarr on 2026-12-21: Date instead of moment,
// the duration in seconds; no Cancel: XG
// starts a queued run at once, so there is nothing to cancel; a name without series or
// the calling app's User-Agent, which XG's runs do not have; XG's phone cards
// (data-cell, data-label).
import React, { useEffect, useState } from 'react';
import { Command } from 'Api/types';
import Icon, { IconProps } from 'Components/Icon';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import TableRow from 'Components/Table/TableRow';
import { icons, kinds } from 'Helpers/Props';
import { useUiSettings } from 'Settings/UI/uiSettings';
import { formatDate, parseDate } from 'Utilities/Date/dateParts';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';
import { fromNow } from 'Utilities/Date/relativeTime';
import translate from 'Utilities/String/translate';
import styles from './QueuedTaskRow.module.css';

const titleCase = (value: string) => value.charAt(0).toUpperCase() + value.slice(1);

function getStatusIconProps(status: string, message: string | null): IconProps {
  const title = titleCase(status);

  switch (status) {
    case 'queued':
      return {
        name: icons.PENDING,
        title,
      };

    case 'started':
      return {
        name: icons.REFRESH,
        isSpinning: true,
        title,
      };

    case 'completed':
      return {
        name: icons.CHECK,
        kind: kinds.SUCCESS,
        title: message == null ? title : `${title}: ${message}`,
      };

    case 'failed':
      return {
        name: icons.FATAL,
        kind: kinds.DANGER,
        title: `${title}: ${message}`,
      };

    default:
      return {
        name: icons.UNKNOWN,
        title,
      };
  }
}

function getFormattedDates(
  queued: string,
  started: string | null,
  ended: string | null,
  showRelativeDates: boolean,
  shortDateFormat: string
) {
  const format = (date: string | null) => {
    const parsed = parseDate(date);

    if (!parsed) {
      return '-';
    }

    return showRelativeDates ? fromNow(date) : formatDate(parsed, shortDateFormat);
  };

  return {
    queuedAt: format(queued),
    startedAt: format(started),
    endedAt: format(ended),
  };
}

export default function QueuedTaskRow(props: Command) {
  const { trigger, commandName, queued, started, ended, status, duration, message } = props;

  const { longDateFormat, shortDateFormat, showRelativeDates, timeFormat } = useUiSettings();

  const [times, setTimes] = useState(
    getFormattedDates(queued, started, ended, showRelativeDates, shortDateFormat)
  );

  useEffect(() => {
    setTimes(getFormattedDates(queued, started, ended, showRelativeDates, shortDateFormat));

    const timeout = setTimeout(() => {
      setTimes(getFormattedDates(queued, started, ended, showRelativeDates, shortDateFormat));
    }, 30000);

    return () => {
      clearTimeout(timeout);
    };
  }, [queued, started, ended, showRelativeDates, shortDateFormat, setTimes]);

  const { queuedAt, startedAt, endedAt } = times;

  let triggerIcon = icons.QUICK;

  if (trigger === 'manual') {
    triggerIcon = icons.INTERACTIVE;
  } else if (trigger === 'scheduled') {
    triggerIcon = icons.SCHEDULED;
  }

  return (
    <TableRow>
      <TableRowCell className={styles.trigger}>
        <span className={styles.triggerContent}>
          <Icon name={triggerIcon} title={titleCase(trigger)} />

          <Icon {...getStatusIconProps(status, message)} />
        </span>
      </TableRowCell>

      <TableRowCell data-cell="name">
        <span className={styles.commandName}>{commandName}</span>
      </TableRowCell>

      <TableRowCell className={styles.queued} data-label={translate('Queued')} title={formatDateTime(queued, longDateFormat, timeFormat)}>
        {queuedAt}
      </TableRowCell>

      <TableRowCell className={styles.started} data-label={translate('Started')} title={formatDateTime(started, longDateFormat, timeFormat)}>
        {startedAt}
      </TableRowCell>

      <TableRowCell className={styles.ended} data-label={translate('Ended')} title={formatDateTime(ended, longDateFormat, timeFormat)}>
        {endedAt}
      </TableRowCell>

      <TableRowCell className={styles.duration} data-label={translate('Duration')}>
        {duration == null ? '' : formatTimeSpan(duration) || '00:00:00'}
      </TableRowCell>

      <TableRowCell className={styles.actions} data-cell="actions" />
    </TableRow>
  );
}
