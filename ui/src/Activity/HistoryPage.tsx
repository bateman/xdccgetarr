import React, { useState } from 'react';
import { useHistory } from 'Api/hooks';
import { HistoryItem } from 'Api/types';
import Alert from 'Components/Alert';
import Icon, { IconKind, IconName } from 'Components/Icon';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TablePager from 'Components/Table/TablePager';
import TableRow from 'Components/Table/TableRow';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import { formatBytes, formatTime } from 'Utilities/Number/format';
import breakableName from 'Utilities/String/breakableName';
import styles from './HistoryPage.module.css';

const PAGE_SIZE = 50;

const columns: Column[] = [
  { name: 'status', label: '', isVisible: true },
  { name: 'name', label: 'Name', isVisible: true },
  { name: 'category', label: 'Category', isVisible: true },
  { name: 'client', label: 'Client', isVisible: true },
  { name: 'size', label: 'Size', isVisible: true },
  { name: 'completed', label: 'Completed', isVisible: true },
  { name: 'failMessage', label: 'Message', isVisible: true },
];

function historyStatus(item: HistoryItem): {
  name: IconName;
  kind: IconKind;
  title: string;
} {
  switch (item.status) {
    case 'completed':
      return { name: icons.CHECK_CIRCLE, kind: kinds.SUCCESS, title: 'Completed' };
    case 'failed':
      return { name: icons.DANGER, kind: kinds.DANGER, title: 'Failed' };
    default:
      return { name: icons.DOWNLOADING, kind: kinds.DEFAULT, title: 'Not finished' };
  }
}

function HistoryPage() {
  const [page, setPage] = useState(1);
  const { data, isLoading, error, isFetching } = useHistory(page, PAGE_SIZE);

  const totalPages = data ? Math.max(1, Math.ceil(data.totalRecords / PAGE_SIZE)) : 1;
  const goTo = (target: number) => setPage(Math.min(Math.max(target, 1), totalPages));

  return (
    <PageContent title="History">
      <PageContentBody>
        {isLoading ? <LoadingIndicator /> : null}
        {error ? <Alert kind={kinds.DANGER}>Could not load the history: {error.message}</Alert> : null}
        {data && data.totalRecords === 0 ? (
          <div className={styles.empty}>
            No download for Sonarr, Radarr or Prowlarr has finished yet.
          </div>
        ) : null}
        {data && data.totalRecords > 0 ? (
          <>
            <Table columns={columns}>
              <TableBody>
                {data.records.map((item) => {
                  const status = historyStatus(item);

                  return (
                    <TableRow key={item.nzoId}>
                      <TableRowCell>
                        <Icon name={status.name} kind={status.kind} title={status.title} />
                      </TableRowCell>
                      <TableRowCell data-cell="name">
                        <span className={styles.name}>{breakableName(item.name)}</span>
                      </TableRowCell>
                      <TableRowCell data-label="Category">{item.category}</TableRowCell>
                      <TableRowCell data-label="Client">{item.client}</TableRowCell>
                      <TableRowCell data-label="Size">{formatBytes(item.size)}</TableRowCell>
                      <TableRowCell data-label="Completed">{formatTime(item.completed)}</TableRowCell>
                      <TableRowCell className={styles.message} data-cell="wide">
                        {item.failMessage}
                      </TableRowCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
            <TablePager
              page={page}
              totalPages={totalPages}
              totalRecords={data.totalRecords}
              isFetching={isFetching}
              onPageSelect={goTo}
            />
          </>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default HistoryPage;
