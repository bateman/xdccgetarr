import React, { useCallback, useState } from 'react';
import { useClearHistory, useHistory } from 'Api/hooks';
import Alert from 'Components/Alert';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import FilterMenu from 'Components/Menu/FilterMenu';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableOptionsModal from 'Components/Table/TableOptions/TableOptionsModal';
import TablePager from 'Components/Table/TablePager';
import { Filter } from 'Filters/Filter';
import usePage from 'Helpers/Hooks/usePage';
import { align, icons, kinds } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import { TableOptionsChangePayload } from 'typings/Table';
import {
  setHistoryOption,
  setHistoryOptions,
  setHistorySort,
  useHistoryOptions,
} from './historyOptionsStore';
import HistoryRow from './HistoryRow';

// as Sonarr's useHistory.ts; XG filters by the key, /history?filter=
const FILTERS: Filter[] = [
  { key: 'all', label: 'All', filters: [] },
  { key: 'completed', label: 'Completed', filters: [{ key: 'status', value: 'completed', type: 'equal' }] },
  { key: 'failed', label: 'Failed', filters: [{ key: 'status', value: 'failed', type: 'equal' }] },
  { key: 'manual', label: 'Manual', filters: [{ key: 'manual', value: [true], type: 'equal' }] },
];

function HistoryPage() {
  const { columns, pageSize, sortKey, sortDirection, selectedFilterKey } = useHistoryOptions();
  const { page, goToPage } = usePage('history');
  const [isTableOptionsModalOpen, setIsTableOptionsModalOpen] = useState(false);
  const [isClearModalOpen, setIsClearModalOpen] = useState(false);
  const clear = useClearHistory();
  const { data, isLoading, error, isFetching, refetch } = useHistory({
    page,
    pageSize,
    sortKey,
    sortDirection,
    filter: String(selectedFilterKey),
  });

  const totalPages = data ? Math.max(1, Math.ceil(data.totalRecords / pageSize)) : 1;
  const goTo = (target: number) => goToPage(Math.min(Math.max(target, 1), totalPages));

  const handleClearConfirmed = () => {
    setIsClearModalOpen(false);
    clear.mutate(undefined, { onSuccess: () => goToPage(1) });
  };

  // as Sonarr: back to the first page, where the newest downloads are
  const handleRefreshPress = () => (page === 1 ? refetch() : goToPage(1));

  // a filter leaves fewer pages: from the first one
  const handleFilterSelect = (key: string | number) => {
    setHistoryOption('selectedFilterKey', key);
    goToPage(1);
  };

  const handleSortPress = useCallback((name: string, direction?: SortDirection) => {
    setHistorySort({ sortKey: name, sortDirection: direction });
  }, []);

  const handleTableOptionChange = (payload: TableOptionsChangePayload) => {
    setHistoryOptions(payload);

    if (payload.pageSize) {
      goToPage(1);
    }
  };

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

        <ToolbarItem
          id="clear"
          priority={1}
          groupId="left"
          label="Clear"
          iconName={icons.CLEAR}
          isSpinning={clear.isPending}
          onPress={() => setIsClearModalOpen(true)}
        />

        <PageToolbarSpacer />

        <ToolbarItem
          id="options"
          priority={2}
          groupId="right"
          label="Options"
          iconName={icons.TABLE}
          onPress={() => setIsTableOptionsModalOpen(true)}
        />

        <ToolbarItem id="filter" pinned={true}>
          <FilterMenu
            alignMenu={align.RIGHT}
            selectedFilterKey={selectedFilterKey}
            filters={FILTERS}
            customFilters={[]}
            onFilterSelect={handleFilterSelect}
          />
        </ToolbarItem>
      </PageToolbar>

      <PageContentBody>
        <PageHeading scope="Activity" title="History" />

        {isLoading ? <LoadingIndicator /> : null}
        {!isFetching && error ? <Alert kind={kinds.DANGER}>Unable to load history</Alert> : null}
        {clear.error ? (
          <Alert kind={kinds.DANGER}>Could not clear the history: {clear.error.message}</Alert>
        ) : null}
        {!error && data && data.totalRecords === 0 ? (
          <Alert kind={kinds.INFO}>No history found</Alert>
        ) : null}
        {!error && data && data.totalRecords > 0 ? (
          <div>
            <Table
              columns={columns}
              pageSize={pageSize}
              sortKey={sortKey}
              sortDirection={sortDirection}
              onTableOptionChange={handleTableOptionChange}
              onSortPress={handleSortPress}
            >
              <TableBody>
                {data.records.map((item) => (
                  <HistoryRow key={item.id} item={item} columns={columns} />
                ))}
              </TableBody>
            </Table>

            <TablePager
              page={page}
              totalPages={totalPages}
              totalRecords={data.totalRecords}
              isFetching={isFetching}
              onPageSelect={goTo}
            />
          </div>
        ) : null}
      </PageContentBody>

      <ConfirmModal
        isOpen={isClearModalOpen}
        kind={kinds.DANGER}
        title="Clear History"
        message="Are you sure you want to clear the history? The files and the jobs of the apps stay."
        confirmLabel="Clear"
        onConfirm={handleClearConfirmed}
        onCancel={() => setIsClearModalOpen(false)}
      />

      <TableOptionsModal
        isOpen={isTableOptionsModalOpen}
        columns={columns}
        pageSize={pageSize}
        onTableOptionChange={handleTableOptionChange}
        onModalClose={() => setIsTableOptionsModalOpen(false)}
      />
    </PageContent>
  );
}

export default HistoryPage;
