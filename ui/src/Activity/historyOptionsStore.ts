// The table options of the history, as Sonarr's Activity/History/historyOptionsStore.ts,
// with the columns of XG's downloads; the sort keys are the ones /history takes
import { createOptionsStore, PageableOptions } from 'Helpers/Hooks/useOptionsStore';

export type HistoryOptions = PageableOptions;

const { useOptions, setOptions, setOption, setSort } = createOptionsStore<HistoryOptions>(
  'history_options',
  () => ({
    pageSize: 20,
    selectedFilterKey: 'all',
    sortKey: 'completed',
    sortDirection: 'descending',
    columns: [
      {
        name: 'status',
        label: '',
        columnLabel: 'Event Type',
        isVisible: true,
        isModifiable: 'onlyPosition',
      },
      { name: 'name', label: 'Name', isSortable: true, isVisible: true },
      { name: 'category', label: 'Category', isVisible: true },
      { name: 'client', label: 'Client', isSortable: true, isVisible: true },
      { name: 'bot', label: 'Bot', isSortable: true, isVisible: true },
      { name: 'network', label: 'Network', isSortable: true, isVisible: false },
      { name: 'size', label: 'Size', isSortable: true, isVisible: true },
      { name: 'duration', label: 'Duration', isSortable: true, isVisible: true },
      { name: 'completed', label: 'Date', isSortable: true, isVisible: true },
      {
        name: 'details',
        label: '',
        columnLabel: 'Details',
        isVisible: true,
        isModifiable: 'onlyPosition',
      },
    ],
  })
);

export const useHistoryOptions = useOptions;
export const setHistoryOptions = setOptions;
export const setHistoryOption = setOption;
export const setHistorySort = setSort;
