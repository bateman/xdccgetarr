/* modified for XDCCGetarr on 2026-12-20: a custom filter is a saved search of XG (a term and a size, named by its guid), not a list of property filters. */
import { FilterBuilderTypes } from 'Helpers/Props/filterBuilderTypes';
import { DateFilterValue, FilterType } from 'Helpers/Props/filterTypes';

export interface FilterBuilderPropOption {
  id: string;
  name: string;
}

export interface FilterBuilderProp<T> {
  name: string;
  label: string | (() => string);
  type: FilterBuilderTypes;
  valueType?: string;
  optionsSelector?: (items: ReadonlyArray<T>) => FilterBuilderPropOption[];
}

export interface PropertyFilter {
  key: string;
  value: string | string[] | number[] | boolean[] | DateFilterValue;
  type: FilterType;
}

export interface Filter {
  key: string | number;
  label: string | (() => string);
  filters: PropertyFilter[];
}

export interface CustomFilter {
  // the guid of the saved search
  id: string;
  label: string;
  term: string;
  // bytes a packet must be larger than, 0 for any
  size: number;
}
