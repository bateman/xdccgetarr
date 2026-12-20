// The rows a table has selected, kept by the page (no select store): Sonarr's
// toggleSelected, with its shift-click ranges. A row's TableSelectCell adds itself
// when it mounts and leaves when it unmounts, so only the rows shown count.
import { useCallback, useMemo, useState } from 'react';
import { CheckInputChanged } from 'typings/inputs';
import { SelectStateInputProps } from 'typings/props';
import toggleSelected from 'Utilities/Table/toggleSelected';

type Id = string | number;

interface SelectState {
  allSelected: boolean;
  allUnselected: boolean;
  lastToggled: Id | null;
  selectedState: Record<Id, boolean>;
}

const initialState: SelectState = {
  allSelected: false,
  allUnselected: true,
  lastToggled: null,
  selectedState: {},
};

function selectAll(state: SelectState, isSelected: boolean): SelectState {
  const ids = Object.keys(state.selectedState);

  return {
    allSelected: isSelected || ids.length === 0,
    allUnselected: !isSelected || ids.length === 0,
    lastToggled: null,
    selectedState: Object.fromEntries(ids.map((id) => [id, isSelected])),
  };
}

function useSelectState() {
  const [state, setState] = useState(initialState);

  // items: the rows in the order they are shown, for a shift-click's range
  const toggle = useCallback(
    <T extends Id>({ id, value, shiftKey }: SelectStateInputProps<T>, items: { id: T }[]) => {
      setState((current) => {
        const next = toggleSelected(current, items, id, value, shiftKey);

        // a row coming or going is no click: a later shift-click starts from the last
        // one, unless that row is gone
        if (value === null) {
          return { ...next, lastToggled: current.lastToggled === id ? null : current.lastToggled };
        }

        return id in current.selectedState ? next : { ...next, lastToggled: current.lastToggled };
      });
    },
    []
  );

  const handleSelectAllChange = useCallback(({ value }: CheckInputChanged) => {
    setState((current) => selectAll(current, value));
  }, []);

  const unselectAll = useCallback(() => {
    setState((current) => selectAll(current, false));
  }, []);

  const selectedIds = useMemo(
    () =>
      Object.entries(state.selectedState)
        .filter(([, isSelected]) => isSelected)
        .map(([id]) => id),
    [state.selectedState]
  );

  return {
    allSelected: state.allSelected,
    allUnselected: state.allUnselected,
    selectedState: state.selectedState,
    selectedIds,
    toggle,
    handleSelectAllChange,
    unselectAll,
  };
}

export default useSelectState;
