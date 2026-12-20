import React, { useState } from 'react';
import { useHistory } from 'Api/hooks';
import { HistoryItem } from 'Api/types';
import Alert from 'Components/Alert';
import Icon, { IconKind, IconName } from 'Components/Icon';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TablePager from 'Components/Table/TablePager';
import TableRow from 'Components/Table/TableRow';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import { icons, kinds } from 'Helpers/Props';
import { formatBytes } from 'Utilities/Number/format';
import breakableName from 'Utilities/String/breakableName';
import styles from './HistoryPage.module.css';

const PAGE_SIZE = 50;

const columns: Column[] = [
  { name: 'status', label: '', isVisible: true },
  { name: 'name', label: 'Name', isVisible: true },
  { name: 'category', label: 'Category', isVisible: true },
  { name: 'client', label: 'Client', isVisible: true },
  { name: 'size', label: 'Size', isVisible: true },
  { name: 'completed', label: 'Date', isVisible: true },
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
  const { data, isLoading, error, isFetching, refetch } = useHistory(page, PAGE_SIZE);

  const totalPages = data ? Math.max(1, Math.ceil(data.totalRecords / PAGE_SIZE)) : 1;
  const goTo = (target: number) => setPage(Math.min(Math.max(target, 1), totalPages));

  // as Sonarr: back to the first page, where the newest jobs are
  const handleRefreshPress = () => (page === 1 ? refetch() : setPage(1));

  return (
    <PageContent title="History">
      <PageToolbar>
        <ToolbarItem
          id="refresh"
          priority={1}
          groupId="left"
          label="Refresh"
          iconName={icons.REFRESH}
          isSpinning={isFetching}
          onPress={handleRefreshPress}
        />
      </PageToolbar>

      <PageContentBody>
        <PageHeading scope="Activity" title="History" />

        {isLoading ? <LoadingIndicator /> : null}
        {!isFetching && error ? <Alert kind={kinds.DANGER}>Unable to load history</Alert> : null}
        {!error && data && data.totalRecords === 0 ? (
          <Alert kind={kinds.INFO}>No history found</Alert>
        ) : null}
        {!error && data && data.totalRecords > 0 ? (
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
                      <RelativeDateCell date={item.completed} data-label="Date" />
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
