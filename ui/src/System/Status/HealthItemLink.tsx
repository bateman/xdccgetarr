/* modified for XDCCGetarr on 2026-12-20: XG's checks and the pages that fix them. */
import React from 'react';
import IconButton from 'Components/Link/IconButton';
import { icons } from 'Helpers/Props';

interface HealthItemLinkProps {
  source: string;
}

function HealthItemLink(props: HealthItemLinkProps) {
  const { source } = props;

  switch (source) {
    case 'ServerCheck':
    case 'ChannelCheck':
      return (
        <IconButton
          name={icons.SETTINGS}
          title="Networks"
          aria-label="Networks"
          to="/networks"
        />
      );
    case 'ApiKeyCheck':
      return (
        <IconButton
          name={icons.SETTINGS}
          title="API Keys"
          aria-label="API Keys"
          to="/settings/apikeys"
        />
      );
    case 'FolderCheck':
      return (
        <IconButton
          name={icons.SETTINGS}
          title="General Settings"
          aria-label="General Settings"
          to="/settings/general"
        />
      );
    default:
      return null;
  }
}

export default HealthItemLink;
