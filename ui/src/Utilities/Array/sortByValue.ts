// A list XG sends whole, sorted in the browser by the value of the column picked
// (numbers as numbers, text as Sonarr's sortByProp compares it); in XG's order
// until a column is picked
import { SortDirection } from 'Helpers/Props/sortDirections';

export type SortValues<T> = Record<string, (item: T) => string | number>;

function sortByValue<T>(
  items: T[],
  values: SortValues<T>,
  sortKey?: string,
  sortDirection?: SortDirection
) {
  const value = sortKey ? values[sortKey] : undefined;

  if (!value) {
    return items;
  }

  const direction = sortDirection === 'descending' ? -1 : 1;

  return [...items].sort((a, b) => {
    const x = value(a);
    const y = value(b);
    const order =
      typeof x === 'number' && typeof y === 'number'
        ? x - y
        : String(x).localeCompare(String(y), undefined, { numeric: true, sensitivity: 'base' });

    return order * direction;
  });
}

export default sortByValue;
