// Based on Sonarr's System/Status/About/StartTime.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-20: no moment; the uptime counts on from the one
// XG reported, so the browser's clock does not matter.
// modified for XDCCGetarr on 2026-12-21: the start in the UI settings' formats.
import React, { useEffect, useState } from 'react';
import { useUiSettings } from 'Settings/UI/uiSettings';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';

interface StartTimeProps {
  startTime: string;
  uptimeSeconds: number;
  // when XG reported the uptime, in milliseconds since the epoch
  updatedAt: number;
}

function StartTime({ startTime, uptimeSeconds, updatedAt }: StartTimeProps) {
  const [time, setTime] = useState(Date.now());
  const { longDateFormat, timeFormat } = useUiSettings();

  useEffect(() => {
    const interval = setInterval(() => setTime(Date.now()), 1000);

    return () => {
      clearInterval(interval);
    };
  }, []);

  const uptime = formatTimeSpan(uptimeSeconds + Math.max(0, time - updatedAt) / 1000);

  return <span title={formatDateTime(startTime, longDateFormat, timeFormat, { includeSeconds: true })}>{uptime}</span>;
}

export default StartTime;
