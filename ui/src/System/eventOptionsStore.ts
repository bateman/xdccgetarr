// The table options of the events, as Sonarr's System/Events/eventOptionsStore.tsx:
// the page size only, the columns are fixed
import { createOptionsStore, PageableOptions } from 'Helpers/Hooks/useOptionsStore';

export type EventOptions = PageableOptions;

const { useOptions, setOptions, setOption, setSort } = createOptionsStore<EventOptions>(
  'event_options',
  () => ({
    pageSize: 50,
    selectedFilterKey: 'all',
    sortKey: 'time',
    sortDirection: 'descending',
    columns: [
      {
        name: 'level',
        label: '',
        columnLabel: 'Level',
        isSortable: false,
        isVisible: true,
        isModifiable: 'disabled',
      },
      { name: 'time', label: 'Time', isSortable: true, isVisible: true, isModifiable: 'disabled' },
      { name: 'type', label: 'Event', isVisible: true, isModifiable: 'disabled' },
      { name: 'objects', label: 'Name', isVisible: true, isModifiable: 'disabled' },
    ],
  })
);

export const useEventOptions = useOptions;
export const setEventOptions = setOptions;
export const setEventOption = setOption;
export const setEventSort = setSort;
