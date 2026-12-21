// Based on Sonarr's System/Tasks/Tasks.tsx (GPL-3.0-or-later), modified for
// XDCCGetarr on 2026-12-21: the tasks asked again when a run in the queue ends, as
// XG pushes no command updates.
import { useQueryClient } from '@tanstack/react-query';
import React, { useEffect, useRef } from 'react';
import { isCommandExecuting, useCommands } from 'Api/hooks';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import translate from 'Utilities/String/translate';
import QueuedTasks from './Queued/QueuedTasks';
import ScheduledTasks from './Scheduled/ScheduledTasks';

// a run that ended changes its task's last and next execution
function useRefreshTasksOnCommandEnd() {
  const queryClient = useQueryClient();
  const { data } = useCommands();
  const executing = useRef<Set<number>>(new Set());

  useEffect(() => {
    const now = new Set((data ?? []).filter(isCommandExecuting).map((command) => command.id));
    const ended = [...executing.current].some((id) => !now.has(id));
    executing.current = now;

    if (ended) {
      queryClient.invalidateQueries({ queryKey: ['system', 'task'] });
    }
  }, [data, queryClient]);
}

function TasksPage() {
  useRefreshTasksOnCommandEnd();

  return (
    <PageContent title={translate('Tasks')}>
      <PageContentBody>
        <PageHeading scope={translate('System')} title={translate('Tasks')} />
        <ScheduledTasks />
        <QueuedTasks />
      </PageContentBody>
    </PageContent>
  );
}

export default TasksPage;
