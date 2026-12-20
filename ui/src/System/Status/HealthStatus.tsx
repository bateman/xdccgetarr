/* modified for XDCCGetarr on 2026-12-20: no SignalR reconnect to refetch on: useHealth polls slowly instead. */
import React, { useMemo } from 'react';
import { useHealth } from 'Api/hooks';
import PageSidebarStatus from 'Components/Page/Sidebar/PageSidebarStatus';

function HealthStatus() {
  const { data } = useHealth();

  const { count, errors, warnings } = useMemo(() => {
    let errors = false;
    let warnings = false;

    (data ?? []).forEach((item) => {
      if (item.type === 'error') {
        errors = true;
      }

      if (item.type === 'warning') {
        warnings = true;
      }
    });

    return {
      count: data?.length ?? 0,
      errors,
      warnings,
    };
  }, [data]);

  return (
    <PageSidebarStatus
      aria-label={count === 1 ? '1 health issue' : `${count} health issues`}
      count={count}
      errors={errors}
      warnings={warnings}
    />
  );
}

export default HealthStatus;
