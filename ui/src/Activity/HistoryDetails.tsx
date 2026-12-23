/* modified for XDCCGetarr on 2026-12-20: what XG knows of a download, the same list whether it failed (grab id and message too) or completed (its file too). */
import React from 'react';
import { HistoryItem } from 'Api/types';
import DescriptionList from 'Components/DescriptionList/DescriptionList';
import DescriptionListItem from 'Components/DescriptionList/DescriptionListItem';
import { useUiSettings } from 'Settings/UI/uiSettings';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatTimeSpan from 'Utilities/Date/formatTimeSpan';
import formatBytes from 'Utilities/Number/formatBytes';
import styles from './HistoryDetails.module.css';

interface HistoryDetailsProps {
  item: HistoryItem;
}

function HistoryDetails({ item }: HistoryDetailsProps) {
  const { status, name, nzoId, failMessage, category, manual, bot, network, size, added, completed, duration, storage } = item;
  const { shortDateFormat, timeFormat } = useUiSettings();
  const client = manual ? 'Manual' : item.client;
  const dateTime = (date: string) => formatDateTime(date, shortDateFormat, timeFormat, { includeSeconds: true });

  return (
    <DescriptionList>
      <DescriptionListItem
        descriptionClassName={styles.description}
        title="Name"
        data={name}
      />

      {status === 'failed' && nzoId ? (
        <DescriptionListItem
          title="Grab ID"
          data={nzoId}
        />
      ) : null}

      {failMessage ? (
        <DescriptionListItem
          descriptionClassName={styles.description}
          title="Message"
          data={failMessage}
        />
      ) : null}

      {category ? (
        <DescriptionListItem
          title="Category"
          data={category}
        />
      ) : null}

      {client ? (
        <DescriptionListItem
          title="Client"
          data={client}
        />
      ) : null}

      {bot ? (
        <DescriptionListItem
          descriptionClassName={styles.description}
          title="Bot"
          data={bot}
        />
      ) : null}

      {network ? (
        <DescriptionListItem
          title="Network"
          data={network}
        />
      ) : null}

      {size ? (
        <DescriptionListItem
          title="Size"
          data={formatBytes(size)}
        />
      ) : null}

      {added ? (
        <DescriptionListItem
          title="Added"
          data={dateTime(added)}
        />
      ) : null}

      {completed ? (
        <DescriptionListItem
          title="Ended"
          data={dateTime(completed)}
        />
      ) : null}

      {duration ? (
        <DescriptionListItem
          title="Duration"
          data={formatTimeSpan(duration)}
        />
      ) : null}

      {storage ? (
        <DescriptionListItem
          descriptionClassName={styles.description}
          title="Source"
          data={storage}
        />
      ) : null}
    </DescriptionList>
  );
}

export default HistoryDetails;
