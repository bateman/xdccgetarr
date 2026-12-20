// Based on Sonarr's System/Status/About/StartTime.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-20: no moment and no UI settings; the uptime
// counts on from the one XG reported, so the browser's clock does not matter.
import React, { useEffect, useState } from 'react';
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

  useEffect(() => {
    const interval = setInterval(() => setTime(Date.now()), 1000);

    return () => {
      clearInterval(interval);
    };
  }, []);

  const uptime = formatTimeSpan(uptimeSeconds + Math.max(0, time - updatedAt) / 1000);

  return <span title={formatDateTime(startTime, { includeSeconds: true })}>{uptime}</span>;
}

export default StartTime;
