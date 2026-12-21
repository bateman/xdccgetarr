import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { Connection } from 'Api/types';
import { createQueryClient, ROUTES } from 'App/App';

const discordFields = [
  { name: 'webHookUrl', label: 'Webhook URL', helpText: 'Discord channel webhook url', type: 'url', privacy: 'apiKey', required: true, value: '' },
  { name: 'username', label: 'Username', type: 'textbox', privacy: 'userName', required: false, value: '' },
];
const webhookFields = [
  { name: 'url', label: 'Webhook URL', type: 'url', privacy: 'normal', required: true, value: '' },
  { name: 'method', label: 'Method', type: 'select', privacy: 'normal', required: false, value: 'POST', selectOptions: ['POST', 'PUT'] },
  { name: 'password', label: 'Password', type: 'password', privacy: 'password', required: false, value: '' },
];
const none = { onGrab: false, onDownload: false, onFailure: false, onHealthIssue: false, onHealthRestored: false, includeHealthWarnings: false };
const schema = [
  { id: 0, name: 'Discord', implementation: 'Discord', implementationName: 'Discord', ...none, fields: discordFields },
  { id: 0, name: 'Webhook', implementation: 'Webhook', implementationName: 'Webhook', ...none, fields: webhookFields },
];

describe('Settings › Connect', () => {
  afterEach(() => vi.unstubAllGlobals());

  function mockApi(initial: Connection[] = [], testFails = false) {
    let connections = [...initial];
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      const path = new URL(url, 'http://localhost').pathname.replace('/api/v1', '');
      const method = init?.method ?? 'GET';
      const body = init?.body ? JSON.parse(String(init.body)) : undefined;
      const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });
      if (path === '/auth') return json({ loggedIn: true });
      if (path === '/health') return json([]);
      if (path === '/notification/schema') return json(schema);
      if (path === '/notification' && method === 'GET') return json(connections);
      // the web password, as XG: every change and the Test of a saved one
      const denied = () =>
        body?.password === 'web'
          ? null
          : json({ message: body?.password ? 'The password is wrong' : 'The web password is needed to change the connections', passwordRequired: true }, 401);
      if (path === '/notification/test' && body?.id && denied()) return denied() as Response;
      if (path === '/notification/test') return testFails ? json({ message: 'The server answered 404 Not Found' }, 400) : json({});
      if ((path === '/notification' && method === 'POST') || /^\/notification\/\d+$/.test(path)) {
        if (denied()) return denied() as Response;
      }
      if (path === '/notification' && method === 'POST') {
        const added = { ...body, id: connections.length + 1 };
        connections.push(added);
        return json(added, 201);
      }
      const id = path.match(/^\/notification\/(\d+)$/);
      if (id && method === 'PUT') {
        connections = connections.map((c) => (c.id === Number(id[1]) ? { ...body } : c));
        return json(body);
      }
      if (id && method === 'DELETE') {
        connections = connections.filter((c) => c.id !== Number(id[1]));
        return new Response(null, { status: 204 });
      }
      return json({ message: 'not found' }, 404);
    });
    vi.stubGlobal('fetch', fetchMock);
    return fetchMock;
  }

  const calls = (fetchMock: ReturnType<typeof mockApi>, method: string, suffix: string) =>
    fetchMock.mock.calls
      .filter(([url, init]) => (init?.method ?? 'GET') === method && String(url).endsWith(suffix))
      .map(([, init]) => JSON.parse(String(init?.body ?? 'null')));

  function renderAt(path: string) {
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={createMemoryRouter(ROUTES, { initialEntries: [path] })} />
      </QueryClientProvider>
    );
  }

  it('adds a Discord connection through the list of providers', async () => {
    const fetchMock = mockApi();
    renderAt('/settings/connect');

    fireEvent.click(await screen.findByLabelText('Add Connection'));
    fireEvent.click(await screen.findByLabelText('Add Discord'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Add Connection - Discord')).toBeTruthy();

    // the URL is required
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(calls(fetchMock, 'POST', '/notification')).toHaveLength(0);

    fireEvent.change(within(dialog).getByLabelText('Name'), { target: { value: 'Alerts' } });
    fireEvent.click(within(dialog).getByLabelText('On Download'));
    fireEvent.click(within(dialog).getByLabelText('On Failure'));
    fireEvent.change(within(dialog).getByLabelText('Webhook URL'), { target: { value: 'https://discord.example/api/webhooks/1/t' } });
    // no Save without the web password
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(calls(fetchMock, 'POST', '/notification')).toHaveLength(0);
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'web' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(calls(fetchMock, 'POST', '/notification')).toHaveLength(1));
    const sent = calls(fetchMock, 'POST', '/notification')[0];
    expect(sent.name).toBe('Alerts');
    expect(sent.password).toBe('web');
    expect(sent.implementation).toBe('Discord');
    expect([sent.onGrab, sent.onDownload, sent.onFailure]).toEqual([false, true, true]);
    expect(sent.fields.find((f: { name: string }) => f.name === 'webHookUrl').value).toBe('https://discord.example/api/webhooks/1/t');

    // its card, with what it is sent for
    const card = await screen.findByLabelText('Edit Connection, Alerts');
    expect(within(card.parentElement as HTMLElement).getByText('On Download')).toBeTruthy();
  });

  it('tests an unsaved connection and shows why it failed', async () => {
    const fetchMock = mockApi([], true);
    renderAt('/settings/connect');
    fireEvent.click(await screen.findByLabelText('Add Connection'));
    fireEvent.click(await screen.findByLabelText('Add Webhook'));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Webhook URL'), { target: { value: 'http://hook.example/in' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Test' }));

    expect(await within(dialog).findByText(/Test failed: The server answered 404/)).toBeTruthy();
    // a new one is tested with no password
    expect(calls(fetchMock, 'POST', '/notification/test')[0].password).toBeUndefined();
    expect(calls(fetchMock, 'POST', '/notification/test')[0].fields.find((f: { name: string }) => f.name === 'url').value).toBe('http://hook.example/in');
    expect(calls(fetchMock, 'POST', '/notification')).toHaveLength(0);
  });

  it('edits and deletes one, the masked token sent back as it came', async () => {
    const saved = {
      ...schema[0],
      id: 1,
      name: 'Alerts',
      onDownload: true,
      fields: discordFields.map((f) => (f.name === 'webHookUrl' ? { ...f, value: 'https://discord.example/********' } : f)),
    } as Connection;
    const fetchMock = mockApi([saved]);
    renderAt('/settings/connect');

    fireEvent.click(await screen.findByLabelText('Edit Connection, Alerts'));
    let dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByLabelText('On Grab'));
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'web' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(calls(fetchMock, 'PUT', '/notification/1')).toHaveLength(1));
    const put = calls(fetchMock, 'PUT', '/notification/1')[0];
    expect(put.onGrab).toBe(true);
    expect(put.fields.find((f: { name: string }) => f.name === 'webHookUrl').value).toBe('https://discord.example/********');

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    fireEvent.click(screen.getByLabelText('Edit Connection, Alerts'));
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Delete' }));
    dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Delete Connection')).toBeTruthy();

    // a wrong password: the confirmation stays, the reason in it, and the login too
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'nope' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    expect(await within(dialog).findByText(/The password is wrong/)).toBeTruthy();
    expect(screen.getByLabelText('Edit Connection, Alerts')).toBeTruthy();

    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'web' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await waitFor(() => expect(calls(fetchMock, 'DELETE', '/notification/1')).toEqual([{ password: 'nope' }, { password: 'web' }]));
    await waitFor(() => expect(screen.queryByLabelText('Edit Connection, Alerts')).toBeNull());
  });

  it('a saved one asks the web password to save or test, the refusal in the modal and the login kept', async () => {
    const saved = { ...schema[1], id: 1, name: 'Hook', onGrab: true, fields: webhookFields.map((f) => (f.name === 'url' ? { ...f, value: 'http://hook.example/in' } : f)) } as Connection;
    const fetchMock = mockApi([saved]);
    renderAt('/settings/connect');

    fireEvent.click(await screen.findByLabelText('Edit Connection, Hook'));
    const dialog = await screen.findByRole('dialog');
    const password = within(dialog).getByLabelText('Password', { selector: '#connectionPassword' }) as HTMLInputElement;
    expect(password.type).toBe('password');
    expect(password.autocomplete).toBe('current-password');

    // a saved one: no Test and no Save without it
    fireEvent.click(within(dialog).getByRole('button', { name: 'Test' }));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(calls(fetchMock, 'POST', '/notification/test')).toHaveLength(0);
    expect(calls(fetchMock, 'PUT', '/notification/1')).toHaveLength(0);

    // a wrong one: the 401 is shown in the modal, not a logout
    fireEvent.change(password, { target: { value: 'nope' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(await within(dialog).findByText('The password is wrong')).toBeTruthy();
    expect(screen.getByRole('dialog')).toBe(dialog);
    // still on Connect, not the login
    expect(screen.getByLabelText('Edit Connection, Hook')).toBeTruthy();

    fireEvent.change(password, { target: { value: 'web' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Test' }));
    expect(await within(dialog).findByText('Test message sent')).toBeTruthy();
    expect(calls(fetchMock, 'POST', '/notification/test')[0]).toMatchObject({ id: 1, password: 'web' });

    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls(fetchMock, 'PUT', '/notification/1').map((b) => b.password)).toEqual(['nope', 'web']);
  });

  it('is in the Settings menu, before General as in Sonarr', async () => {
    mockApi();
    renderAt('/settings/connect');
    const links = await screen.findAllByRole('link');
    const names = links.map((l) => l.textContent);
    expect(names.indexOf('Connect')).toBeGreaterThan(-1);
    expect(names.indexOf('Connect')).toBeLessThan(names.indexOf('General'));
  });
});
