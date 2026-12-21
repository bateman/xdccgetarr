import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, within } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';

describe('Keyboard shortcuts', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  function mockApi() {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        const path = new URL(url, 'http://localhost').pathname.replace('/api/v1', '');
        if (path === '/auth') return new Response(JSON.stringify({ loggedIn: true }));
        if (path === '/system/status') {
          return new Response(JSON.stringify({ version: '1', startTime: '2026-01-01T00:00:00Z', uptimeSeconds: 1 }));
        }
        return new Response(JSON.stringify({ message: 'not found' }), { status: 404 });
      })
    );
  }

  async function renderPage() {
    mockApi();
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={createMemoryRouter(ROUTES, { initialEntries: ['/system/status'] })} />
      </QueryClientProvider>
    );
    await screen.findByText('Uptime');
  }

  // ? is a character: mousetrap takes it on keypress
  const pressQuestionMark = (target: Element = document.body) =>
    fireEvent.keyPress(target, { key: '?', which: 63, charCode: 63, shiftKey: true });

  it('opens the shortcuts modal on ?, lists the shortcuts and closes on Esc', async () => {
    await renderPage();
    expect(screen.queryByRole('dialog')).toBeNull();

    pressQuestionMark();
    const dialog = within(await screen.findByRole('dialog'));
    expect(dialog.getByText('Keyboard Shortcuts')).toBeTruthy();
    const rows = dialog.getAllByText(/^(\?|Esc|ctrl \+ s)$/).map((key) => [key.textContent, key.nextSibling?.textContent]);
    expect(rows).toEqual([
      ['?', 'Open This Modal'],
      ['Esc', 'Close Current Modal'],
      ['ctrl + s', 'Save Settings'],
    ]);
    // XG's header has no search box
    expect(dialog.queryByText('Focus Search Box')).toBeNull();

    fireEvent.keyDown(window, { key: 'Escape', keyCode: 27 });
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('takes no ? typed in a field, as Sonarr', async () => {
    await renderPage();
    const field = document.body.appendChild(document.createElement('input'));

    try {
      pressQuestionMark(field);
      expect(screen.queryByRole('dialog')).toBeNull();
    } finally {
      field.remove();
    }
  });

  it('opens the shortcuts modal from the header, and closes it with its button', async () => {
    await renderPage();
    fireEvent.click(screen.getByTitle('Keyboard Shortcuts'));
    const dialog = within(await screen.findByRole('dialog'));
    expect(dialog.getByText('Open This Modal')).toBeTruthy();

    fireEvent.click(dialog.getByText('Close'));
    expect(screen.queryByRole('dialog')).toBeNull();
  });
});
