// The table options of the queue, as Sonarr's Activity/Queue/queueOptionsStore.ts:
// XG's columns, no removal options (XG has none), and no sort until one is picked
// (XG has no time to sort the files by: they stay in the order XG sends them)
import Column from 'Components/Table/Column';
import { createOptionsStore } from 'Helpers/Hooks/useOptionsStore';
import { SortDirection } from 'Helpers/Props/sortDirections';

export interface QueueOptions {
  pageSize: number;
  sortKey?: string;
  sortDirection: SortDirection;
  columns: Column[];
}

const { useOptions, setOptions, setSort } = createOptionsStore<QueueOptions>(
  'queue_options',
  () => ({
    pageSize: 20,
    sortKey: undefined,
    sortDirection: 'ascending',
    columns: [
      {
        name: 'status',
        label: '',
        columnLabel: 'Status',
        isVisible: true,
        isModifiable: 'onlyPosition',
      },
      { name: 'name', label: 'Name', isSortable: true, isVisible: true },
      { name: 'category', label: 'For', isSortable: true, isVisible: true },
      { name: 'botName', label: 'Bot', isSortable: true, isVisible: true },
      { name: 'size', label: 'Size', isSortable: true, isVisible: true },
      { name: 'speed', label: 'Speed', isSortable: true, isVisible: true },
      { name: 'timeMissing', label: 'Time Left', isSortable: true, isVisible: true },
      { name: 'progress', label: 'Progress', isSortable: true, isVisible: true },
      {
        name: 'actions',
        label: '',
        columnLabel: 'Actions',
        isVisible: true,
        isModifiable: 'onlyPosition',
      },
    ],
  })
);

export const useQueueOptions = useOptions;
export const setQueueOptions = setOptions;
export const setQueueSort = setSort;
