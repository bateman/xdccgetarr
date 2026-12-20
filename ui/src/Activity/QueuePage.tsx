import React, { useCallback, useMemo, useState } from 'react';
import { REMOVE_FILE, useFiles, usePendingGuids, useRemoveFile } from 'Api/hooks';
import { XgFile } from 'Api/types';
import Alert from 'Components/Alert';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { OverflowDivider } from 'Components/Page/Toolbar/Overflow';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSeparator from 'Components/Page/Toolbar/PageToolbarSeparator';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableOptionsModal from 'Components/Table/TableOptions/TableOptionsModal';
import TablePager from 'Components/Table/TablePager';
import usePage from 'Helpers/Hooks/usePage';
import useSelectState from 'Helpers/Hooks/useSelectState';
import { icons, kinds } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import { SelectStateInputProps } from 'typings/props';
import { TableOptionsChangePayload } from 'typings/Table';
import { percent } from 'Utilities/Number/format';
import { setQueueOptions, setQueueSort, useQueueOptions } from './queueOptionsStore';
import QueueRow from './QueueRow';
import RemoveQueueItemModal from './RemoveQueueItemModal';

// XG answers the whole queue: it is sorted and paged here
const SORT_VALUES: Record<string, (file: XgFile) => string | number> = {
  name: (file) => file.name,
  category: (file) => (file.arrJob ? file.arrJob.category : 'manual'),
  botName: (file) => file.botName ?? '',
  size: (file) => file.size,
  speed: (file) => file.speed,
  timeMissing: (file) => file.timeMissing,
  progress: (file) => percent(file.currentSize, file.size),
};

function sortFiles(files: XgFile[], sortKey?: string, sortDirection?: SortDirection) {
  const value = sortKey ? SORT_VALUES[sortKey] : undefined;

  if (!value) {
    return files;
  }

  const direction = sortDirection === 'descending' ? -1 : 1;

  return [...files].sort((a, b) => {
    const x = value(a);
    const y = value(b);
    const order =
      typeof x === 'number' && typeof y === 'number'
        ? x - y
        : String(x).localeCompare(String(y), undefined, { numeric: true, sensitivity: 'base' });

    return order * direction;
  });
}

// the downloads a Remove modal asks about: one row's, or the selected ones
type RemoveTarget = { files: XgFile[]; isSelection: boolean };

function QueuePage() {
  const { columns, pageSize, sortKey, sortDirection } = useQueueOptions();
  const { page, goToPage } = usePage('queue');
  const [removeTarget, setRemoveTarget] = useState<RemoveTarget | null>(null);
  const [isTableOptionsModalOpen, setIsTableOptionsModalOpen] = useState(false);
  const [isRefreshing, setIsRefreshing] = useState(false);
  const [isRemovingSelected, setIsRemovingSelected] = useState(false);
  // the mutation follows only its latest call: a selection's first failure is kept here
  const [removeSelectedError, setRemoveSelectedError] = useState<Error | null>(null);
  const remove = useRemoveFile();
  const removing = usePendingGuids(REMOVE_FILE);

  const select = useSelectState();
  const { toggle, unselectAll } = select;
  const selectedCount = select.selectedIds.length;

  // as Sonarr's queue (Queue.tsx, isRefreshBlocked): no refresh under the user's
  // hands, while rows are selected, a modal is open or a removal runs
  const isRefreshBlocked =
    selectedCount > 0 || !!removeTarget || isTableOptionsModalOpen || removing.length > 0;

  const { data, isLoading, error, refetch } = useFiles({ isPaused: isRefreshBlocked });

  const sorted = useMemo(
    () => sortFiles(data ?? [], sortKey, sortDirection),
    [data, sortKey, sortDirection]
  );
  const totalPages = Math.max(1, Math.ceil(sorted.length / pageSize));
  const currentPage = Math.min(page, totalPages);
  const records = useMemo(
    () => sorted.slice((currentPage - 1) * pageSize, currentPage * pageSize),
    [sorted, currentPage, pageSize]
  );

  // the rows shown, in their order: a shift-click selects a range of them
  const handleSelectedChange = useCallback(
    (change: SelectStateInputProps<string>) =>
      toggle(change, records.map((file) => ({ id: file.guid }))),
    [toggle, records]
  );

  const handleRefreshPress = useCallback(() => {
    setIsRefreshing(true);
    refetch().finally(() => setIsRefreshing(false));
  }, [refetch]);

  const handleRemoveSelectedPress = useCallback(() => {
    setRemoveTarget({
      files: records.filter((file) => select.selectedState[file.guid]),
      isSelection: true,
    });
  }, [records, select.selectedState]);

  const handleRemovePress = useCallback((file: XgFile) => {
    setRemoveTarget({ files: [file], isSelection: false });
  }, []);

  const handleRemoveConfirmed = useCallback(() => {
    if (!removeTarget) {
      return;
    }

    if (removeTarget.isSelection) {
      // one DELETE per file; the first failure shows above the table, as a single one's
      setIsRemovingSelected(true);
      setRemoveSelectedError(null);
      Promise.allSettled(removeTarget.files.map((file) => remove.mutateAsync(file.guid)))
        .then((results) => {
          const failed = results.find((result) => result.status === 'rejected');
          setRemoveSelectedError(failed ? (failed.reason as Error) : null);
        })
        .finally(() => setIsRemovingSelected(false));
      unselectAll();
    } else {
      setRemoveSelectedError(null);
      remove.mutate(removeTarget.files[0].guid);
    }

    setRemoveTarget(null);
  }, [remove, removeTarget, unselectAll]);

  const handleOptionsPress = useCallback(() => setIsTableOptionsModalOpen(true), []);

  const handleSortPress = useCallback((name: string, direction?: SortDirection) => {
    setQueueSort({ sortKey: name, sortDirection: direction });
  }, []);

  const handleTableOptionChange = useCallback(
    (payload: TableOptionsChangePayload) => {
      setQueueOptions(payload);

      if (payload.pageSize) {
        goToPage(1);
      }
    },
    [goToPage]
  );

  return (
    <PageContent title="Queue">
      <PageToolbar>
        <ToolbarItem
          id="refresh"
          priority={1}
          groupId="left-a"
          label="Refresh"
          iconName={icons.REFRESH}
          isSpinning={isLoading || isRefreshing}
          onPress={handleRefreshPress}
        />

        <OverflowDivider groupId="left-a">
          <PageToolbarSeparator />
        </OverflowDivider>

        <ToolbarItem
          id="remove-selected"
          priority={1}
          groupId="left-b"
          label="Remove Selected"
          iconName={icons.REMOVE}
          isDisabled={selectedCount === 0}
          isSpinning={isRemovingSelected}
          onPress={handleRemoveSelectedPress}
        />

        <PageToolbarSpacer />

        <ToolbarItem
          id="options"
          priority={2}
          groupId="right"
          label="Options"
          iconName={icons.TABLE}
          onPress={handleOptionsPress}
        />
      </PageToolbar>

      <PageContentBody>
        <PageHeading scope="Activity" title="Queue" />

        {isLoading ? <LoadingIndicator /> : null}
        {error && !data ? <Alert kind={kinds.DANGER}>Failed to load Queue</Alert> : null}
        {removeSelectedError ?? remove.error ? (
          <Alert kind={kinds.DANGER}>
            Could not remove the download: {(removeSelectedError ?? remove.error)?.message}
          </Alert>
        ) : null}
        {data && data.length === 0 ? <Alert kind={kinds.INFO}>Queue is empty</Alert> : null}
        {records.length > 0 ? (
          <div>
            <Table
              selectAll={true}
              allSelected={select.allSelected}
              allUnselected={select.allUnselected}
              columns={columns}
              pageSize={pageSize}
              sortKey={sortKey}
              sortDirection={sortDirection}
              onTableOptionChange={handleTableOptionChange}
              onSelectAllChange={select.handleSelectAllChange}
              onSortPress={handleSortPress}
            >
              <TableBody>
                {records.map((file) => (
                  <QueueRow
                    key={file.guid}
                    file={file}
                    columns={columns}
                    isSelected={!!select.selectedState[file.guid]}
                    isRemoving={removing.includes(file.guid)}
                    onSelectedChange={handleSelectedChange}
                    onRemovePress={handleRemovePress}
                  />
                ))}
              </TableBody>
            </Table>

            <TablePager
              page={currentPage}
              totalPages={totalPages}
              totalRecords={sorted.length}
              onPageSelect={goToPage}
            />
          </div>
        ) : null}
      </PageContentBody>

      <RemoveQueueItemModal
        isOpen={!!removeTarget}
        sourceTitle={removeTarget?.files[0]?.name}
        selectedCount={removeTarget?.isSelection ? removeTarget.files.length : undefined}
        onRemovePress={handleRemoveConfirmed}
        onModalClose={() => setRemoveTarget(null)}
      />

      <TableOptionsModal
        isOpen={isTableOptionsModalOpen}
        columns={columns}
        pageSize={pageSize}
        maxPageSize={200}
        onTableOptionChange={handleTableOptionChange}
        onModalClose={() => setIsTableOptionsModalOpen(false)}
      />
    </PageContent>
  );
}

export default QueuePage;
