/* modified for XDCCGetarr on 2026-12-20: the row type written here, there is no select store (zustand) to take it from. */
type Id = string | number;

interface SelectStoreModel<TId extends Id> {
  id: TId;
}

function getToggledRange<T extends SelectStoreModel<Id>>(
  items: T[],
  id: number | string,
  lastToggled: number | string
) {
  const lastToggledIndex = items.findIndex((item) => item.id === lastToggled);
  const changedIndex = items.findIndex((item) => item.id === id);
  let lower = 0;
  let upper = 0;

  if (lastToggledIndex > changedIndex) {
    lower = changedIndex;
    upper = lastToggledIndex + 1;
  } else {
    lower = lastToggledIndex;
    upper = changedIndex;
  }

  return {
    lower,
    upper,
  };
}

export default getToggledRange;
