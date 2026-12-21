/* modified for XDCCGetarr on 2026-12-20: what XG knows of a job: a failed one's name, grab id (nzo_id) and message, a completed one's name, category, client, size, added date and file. */
import React from 'react';
import { HistoryItem } from 'Api/types';
import DescriptionList from 'Components/DescriptionList/DescriptionList';
import DescriptionListItem from 'Components/DescriptionList/DescriptionListItem';
import { useUiSettings } from 'Settings/UI/uiSettings';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatBytes from 'Utilities/Number/formatBytes';
import styles from './HistoryDetails.module.css';

interface HistoryDetailsProps {
  item: HistoryItem;
}

function HistoryDetails({ item }: HistoryDetailsProps) {
  const { status, name, nzoId, failMessage, category, client, size, added, storage } = item;
  const { shortDateFormat, timeFormat } = useUiSettings();

  if (status === 'failed') {
    return (
      <DescriptionList>
        <DescriptionListItem
          descriptionClassName={styles.description}
          title="Name"
          data={name}
        />

        {nzoId ? <DescriptionListItem title="Grab ID" data={nzoId} /> : null}

        {failMessage ? (
          <DescriptionListItem
            descriptionClassName={styles.description}
            title="Message"
            data={failMessage}
          />
        ) : null}
      </DescriptionList>
    );
  }

  if (status === 'completed') {
    return (
      <DescriptionList>
        <DescriptionListItem
          descriptionClassName={styles.description}
          title="Name"
          data={name}
        />

        {category ? <DescriptionListItem title="Category" data={category} /> : null}

        {client ? <DescriptionListItem title="Client" data={client} /> : null}

        {size ? <DescriptionListItem title="Size" data={formatBytes(size)} /> : null}

        {added ? (
          <DescriptionListItem
            title="Added"
            data={formatDateTime(added, shortDateFormat, timeFormat, { includeSeconds: true })}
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

  return (
    <DescriptionList>
      <DescriptionListItem
        descriptionClassName={styles.description}
        title="Name"
        data={name}
      />
    </DescriptionList>
  );
}

export default HistoryDetails;
