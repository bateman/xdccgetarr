// The options of the known packets, kept as the other lists' (useOptionsStore):
// the bots filter, as Sonarr's queue hides unknown series items, and the sort
import { createOptionsStore } from 'Helpers/Hooks/useOptionsStore';
import { SortDirection } from 'Helpers/Props/sortDirections';

export interface SearchOptions {
  // all, or excludeOfflineBots: XG's default, as the networks' search and Newznab
  selectedFilterKey: string;
  sortKey: string;
  sortDirection: SortDirection;
}

const { useOptions, setOptions, setSort } = createOptionsStore<SearchOptions>(
  'search_options',
  () => ({
    selectedFilterKey: 'excludeOfflineBots',
    sortKey: 'name',
    sortDirection: 'ascending',
  })
);

export const useSearchOptions = useOptions;
export const setSearchOptions = setOptions;
export const setSearchSort = setSort;
