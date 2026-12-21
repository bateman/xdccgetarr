// Based on Sonarr's Helpers/Hooks/useOptionsStore.ts (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-20: no zustand, @fastify/deepmerge or createPersist: a small store on useSyncExternalStore, kept in localStorage as xdccgetarr_<name>. Columns are saved by name and visibility only (labels may be functions or elements); resetOptionsStores() for the tests; only the functions the pages use.
// modified for XDCCGetarr on 2026-12-21: columns read back in the order they were saved, as Sonarr's mergeColumns, now that Table Options moves them.
import { useSyncExternalStore } from 'react';
import Column from 'Components/Table/Column';
import { SortDirection } from 'Helpers/Props/sortDirections';

type TSettingsWithoutColumns = object;

interface TSettingsWithColumns {
  columns: Column[];
  selectedFilterKey: string | number;
  sortKey: string;
  sortDirection: SortDirection;
}

type TSettings = TSettingsWithoutColumns | TSettingsWithColumns;

export interface PageableOptions {
  pageSize: number;
  selectedFilterKey: string | number;
  sortKey: string;
  sortDirection: SortDirection;
  columns: Column[];
}

export type OptionChanged<T> = {
  name: keyof T;
  value: T[keyof T];
};

const resets: (() => void)[] = [];

export const resetOptionsStores = () => {
  resets.forEach((reset) => reset());
};

export const createOptionsStore = <T extends TSettings>(
  name: string,
  state: () => T
) => {
  const storageKey = `xdccgetarr_${name}`;
  const listeners = new Set<() => void>();
  let current = load();

  function load(): T {
    const defaults = state();

    try {
      const saved = window.localStorage.getItem(storageKey);

      return saved ? merge(JSON.parse(saved), defaults) : defaults;
    } catch {
      return defaults;
    }
  }

  const setState = (update: (state: T) => Partial<T>) => {
    current = { ...current, ...update(current) };

    try {
      window.localStorage.setItem(storageKey, JSON.stringify(persisted(current)));
    } catch {
      // private mode or full: the options last until the page is reloaded
    }

    listeners.forEach((listener) => listener());
  };

  const subscribe = (listener: () => void) => {
    listeners.add(listener);

    return () => {
      listeners.delete(listener);
    };
  };

  resets.push(() => {
    current = state();
    listeners.forEach((listener) => listener());
  });

  const useOptions = () => {
    return useSyncExternalStore(subscribe, () => current);
  };

  const getOptions = () => {
    return current;
  };

  const setOptions = (options: Partial<T>) => {
    if ('sortKey' in options || 'sortDirection' in options) {
      throw new Error('Use setSort to set sortKey and sortDirection');
    }

    setState(() => options);
  };

  const setOption = <K extends keyof T>(key: K, value: T[K]) => {
    if (key === 'sortKey' || key === 'sortDirection') {
      throw new Error('Use setSort to set sortKey and sortDirection');
    }

    const option: Partial<T> = {};

    option[key] = value;
    setState(() => option);
  };

  const setSort = ({
    sortKey,
    sortDirection,
  }: {
    sortKey: string;
    sortDirection?: SortDirection;
  }) => {
    setState((state) => applySort(state, sortKey, sortDirection) as Partial<T>);
  };

  return {
    useOptions,
    getOptions,
    setOptions,
    setOption,
    setSort,
  };
};

const persisted = <T extends TSettings>(state: T) => {
  if ('columns' in state) {
    return {
      ...state,
      columns: state.columns.map(({ name, isVisible }) => ({ name, isVisible })),
    };
  }

  return state;
};

// What was saved, as long as it is still an option of the same type
const merge = <T extends TSettings>(persistedState: unknown, currentState: T) => {
  if (!persistedState || typeof persistedState !== 'object') {
    return currentState;
  }

  const saved = persistedState as Record<string, unknown>;
  const merged: Record<string, unknown> = { ...currentState };

  Object.entries(currentState).forEach(([key, value]) => {
    if (key !== 'columns' && key in saved && (value === undefined || typeof saved[key] === typeof value)) {
      merged[key] = saved[key];
    }
  });

  if ('columns' in currentState && Array.isArray(saved.columns)) {
    merged.columns = mergeColumns(saved.columns as Partial<Column>[], currentState.columns);
  }

  return merged as T;
};

// As Sonarr's: the saved columns in their saved order, with their saved visibility,
// as long as they are still columns; the ones added since at their place in the defaults
// (each once: hand-edited or damaged data may hold a name twice, or no object)
const mergeColumns = (saved: Partial<Column>[], currentColumns: Column[]) => {
  const savedColumns = saved.filter(
    (column, index) =>
      !!column && typeof column === 'object' && saved.findIndex((other) => other?.name === column.name) === index
  );
  const columns: Column[] = [];

  savedColumns.forEach((savedColumn) => {
    const column = currentColumns.find((i) => i.name === savedColumn.name);

    if (column) {
      const { isVisible } = savedColumn;

      columns.push(typeof isVisible === 'boolean' ? { ...column, isVisible } : column);
    }
  });

  currentColumns.forEach((currentColumn, index) => {
    if (!savedColumns.some((i) => i.name === currentColumn.name)) {
      columns.splice(index, 0, currentColumn);
    }
  });

  return columns;
};

export const applySort = <T extends TSettings>(
  state: T,
  sortKey: string,
  sortDirection: SortDirection | undefined
) => {
  if (!('sortKey' in state) || !('sortDirection' in state)) {
    return state;
  }

  let newSortDirection = sortDirection;

  if (sortDirection == null) {
    if (state.sortKey === sortKey) {
      newSortDirection =
        state.sortDirection === 'ascending' ? 'descending' : 'ascending';
    } else {
      newSortDirection = state.sortDirection;
    }
  }

  return {
    sortKey,
    sortDirection: newSortDirection,
  };
};
