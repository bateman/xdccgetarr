import { fireEvent, render, screen, within } from '@testing-library/react';
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import Column from 'Components/Table/Column';
import TableOptionsModal from 'Components/Table/TableOptions/TableOptionsModal';
import { createOptionsStore } from 'Helpers/Hooks/useOptionsStore';

afterEach(() => {
  window.localStorage.clear();
});

const columns: Column[] = [
  { name: 'status', label: '', columnLabel: 'Status', isVisible: true, isModifiable: 'onlyPosition' },
  { name: 'name', label: 'Name', isVisible: true },
  { name: 'size', label: 'Size', isVisible: true },
  { name: 'time', label: 'Time', isVisible: true, isModifiable: 'disabled' },
  { name: 'actions', label: '', columnLabel: 'Actions', isVisible: true, isModifiable: 'onlyPosition' },
];

describe('column order', () => {
  it('reads back the saved order and visibility, a column added since at its place in the defaults', () => {
    window.localStorage.setItem(
      'xdccgetarr_order_test',
      JSON.stringify({
        columns: [
          { name: 'actions', isVisible: true },
          { name: 'size', isVisible: false },
          { name: 'gone', isVisible: true },
          { name: 'status', isVisible: true },
          { name: 'name', isVisible: true },
        ],
      })
    );

    const { getOptions, setOptions } = createOptionsStore('order_test', () => ({ columns }));
    expect(getOptions().columns.map((column) => [column.name, column.isVisible])).toEqual([
      ['actions', true],
      ['size', false],
      ['status', true],
      ['time', true],
      ['name', true],
    ]);
    // the labels are the defaults', never saved
    expect(getOptions().columns[0].columnLabel).toBe('Actions');

    setOptions({ columns: [...getOptions().columns].reverse() });
    const saved = JSON.parse(window.localStorage.getItem('xdccgetarr_order_test')!);
    expect(saved.columns.map((column: Column) => column.name)).toEqual(['name', 'time', 'status', 'size', 'actions']);
  });

  it('takes each saved column once, and keeps the other options of damaged columns', () => {
    window.localStorage.setItem(
      'xdccgetarr_damaged_test',
      JSON.stringify({ pageSize: 25, columns: [{ name: 'name' }, { name: 'name', isVisible: false }, null, { name: 'size' }] })
    );

    const { getOptions } = createOptionsStore('damaged_test', () => ({ pageSize: 50, columns }));
    expect(getOptions().columns.map((column) => [column.name, column.isVisible])).toEqual([
      ['status', true],
      ['name', true],
      ['size', true],
      ['time', true],
      ['actions', true],
    ]);
    expect(getOptions().pageSize).toBe(25);
  });

  it('moves a column but not one that is not modifiable', async () => {
    const onTableOptionChange = vi.fn();
    render(
      <TableOptionsModal
        isOpen={true}
        columns={columns}
        onTableOptionChange={onTableOptionChange}
        onModalClose={() => {}}
      />
    );
    const dialog = screen.getByRole('dialog');

    // no handle and no menu for Time, the others have both
    expect(within(dialog).queryByRole('button', { name: 'Move Time' })).toBeNull();
    expect(within(dialog).queryByTitle('Reorder Time')).toBeNull();
    expect(within(dialog).getByTitle('Reorder Actions')).toBeTruthy();
    // Status and Actions move, but stay visible, as in Sonarr
    expect((within(dialog).getByText('Status').closest('label')?.querySelector('input') as HTMLInputElement).disabled).toBe(true);

    fireEvent.click(within(dialog).getByRole('button', { name: 'Move Name' }));
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Move Name up' }));
    expect(onTableOptionChange.mock.calls[0][0].columns.map((column: Column) => column.name)).toEqual([
      'name',
      'status',
      'size',
      'time',
      'actions',
    ]);
  });
});
