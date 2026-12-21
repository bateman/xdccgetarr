// Based on Sonarr's System/Tasks/Scheduled/ScheduledTaskRow.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-21: Date instead of moment, XG's API hooks, the duration in seconds; a task that has not
// run since XG started shows "-"; no run button for a task XG does not run on demand
// (the stats sample, the IRC queues); an interval under a minute in seconds; XG's
// phone cards (data-cell, data-label); spinning while the task runs, also for a run
// the queue does not hold.
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { isCommandExecuting, useCommand, useExecuteCommand } from 'Api/hooks';
import { Task } from 'Api/types';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import TableRow from 'Components/Table/TableRow';
import { icons } from 'Helpers/Props';
import { useUiSettings } from 'Settings/UI/uiSettings';
import { formatDate, parseDate } from 'Utilities/Date/dateParts';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';
import { fromNow, humanizeDuration } from 'Utilities/Date/relativeTime';
import translate from 'Utilities/String/translate';
import styles from './ScheduledTaskRow.module.css';

function ScheduledTaskRow({
  taskName,
  name,
  interval,
  lastExecution,
  lastStartTime,
  lastDuration,
  nextExecution,
  canRunNow,
  isRunning,
}: Task) {
  const executeCommand = useExecuteCommand();
  const command = useCommand(taskName);
  const { showRelativeDates, longDateFormat, shortDateFormat, timeFormat } = useUiSettings();
  const [time, setTime] = useState(Date.now());

  const runLabel = translate('RunTaskWithName', { name });
  const isQueued = !!(command && command.status === 'queued');
  // XG's isRunning too: the scheduled runs of a frequent task are not in the queue
  const isExecuting = isCommandExecuting(command) || isRunning || executeCommand.isPending;
  const isDisabled = interval === 0;
  const executeNow = !isDisabled && !!nextExecution && time > new Date(nextExecution).getTime();
  const hasNextExecutionTime = !isDisabled && !executeNow;
  const hasLastStartTime = !!lastStartTime;

  const duration = useMemo(() => humanizeDuration(interval), [interval]);

  const { lastExecutionTime, nextExecutionTime } = useMemo(() => {
    const format = (date: string | null) => {
      const parsed = parseDate(date);

      if (!parsed) {
        return '-';
      }

      return showRelativeDates ? fromNow(date, time) : formatDate(parsed, shortDateFormat);
    };

    return {
      lastExecutionTime: format(lastExecution),
      nextExecutionTime: isDisabled ? '-' : format(nextExecution),
    };
  }, [time, isDisabled, lastExecution, nextExecution, showRelativeDates, shortDateFormat]);

  const handleExecutePress = useCallback(() => {
    executeCommand.mutate(taskName);
  }, [taskName, executeCommand]);

  useEffect(() => {
    const interval = setInterval(() => setTime(Date.now()), 1000);

    return () => {
      clearInterval(interval);
    };
  }, [setTime]);

  return (
    <TableRow>
      <TableRowCell data-cell="name">{name}</TableRowCell>
      <TableRowCell className={styles.interval} data-label={translate('Interval')}>
        {isDisabled ? 'disabled' : duration}
      </TableRowCell>

      <TableRowCell
        className={styles.lastExecution}
        data-label={translate('LastExecution')}
        title={formatDateTime(lastExecution, longDateFormat, timeFormat)}
      >
        {lastExecutionTime}
      </TableRowCell>

      {hasLastStartTime && lastDuration != null ? (
        <TableRowCell className={styles.lastDuration} data-label={translate('LastDuration')} title={`${lastDuration} s`}>
          {formatTimeSpan(lastDuration) || '00:00:00'}
        </TableRowCell>
      ) : (
        <TableRowCell className={styles.lastDuration} data-label={translate('LastDuration')}>-</TableRowCell>
      )}

      {isDisabled ? (
        <TableRowCell className={styles.nextExecution} data-label={translate('NextExecution')}>-</TableRowCell>
      ) : null}

      {executeNow && isQueued ? (
        <TableRowCell className={styles.nextExecution} data-label={translate('NextExecution')}>queued</TableRowCell>
      ) : null}

      {executeNow && !isQueued ? (
        <TableRowCell className={styles.nextExecution} data-label={translate('NextExecution')}>now</TableRowCell>
      ) : null}

      {hasNextExecutionTime ? (
        <TableRowCell
          className={styles.nextExecution}
          data-label={translate('NextExecution')}
          title={formatDateTime(nextExecution, longDateFormat, timeFormat, { includeSeconds: true })}
        >
          {nextExecutionTime}
        </TableRowCell>
      ) : null}

      <TableRowCell className={styles.actions} data-cell="actions">
        {canRunNow ? (
          <SpinnerIconButton
            name={icons.REFRESH}
            spinningName={icons.REFRESH}
            title={runLabel}
            aria-label={runLabel}
            isSpinning={isExecuting}
            onPress={handleExecutePress}
          />
        ) : null}
      </TableRowCell>
    </TableRow>
  );
}

export default ScheduledTaskRow;
