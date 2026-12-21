import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';
import { Command, Task } from 'Api/types';
import { fromNow, humanizeDuration } from 'Utilities/Date/relativeTime';

describe('System Tasks', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  const minutesFromNow = (minutes: number) => new Date(Date.now() + minutes * 60_000).toISOString();

  function tasks(): Task[] {
    return [
      {
        id: 3,
        name: 'Backup',
        taskName: 'Backup',
        interval: 10080,
        lastExecution: null,
        lastStartTime: null,
        lastDuration: null,
        nextExecution: minutesFromNow(3 * 24 * 60),
        canRunNow: true,
        isRunning: false,
      },
      {
        id: 1,
        name: 'Remove Offline Bots',
        taskName: 'RemoveOfflineBots',
        interval: 20,
        lastExecution: minutesFromNow(-5),
        lastStartTime: minutesFromNow(-5),
        lastDuration: 0.25,
        nextExecution: minutesFromNow(15),
        canRunNow: true,
        isRunning: false,
      },
      {
        id: 2,
        name: 'Stats Sample',
        taskName: 'StatsSample',
        interval: 5,
        lastExecution: minutesFromNow(-2),
        lastStartTime: minutesFromNow(-2),
        lastDuration: 0.01,
        nextExecution: minutesFromNow(3),
        canRunNow: false,
        isRunning: false,
      },
    ];
  }

  // a run goes until finish() is called; the next GET /command shows it completed
  function mockApi() {
    const commands: Command[] = [
      {
        id: 7,
        name: 'StatsSample',
        commandName: 'Stats Sample',
        message: 'Completed',
        body: {},
        status: 'completed',
        trigger: 'scheduled',
        queued: minutesFromNow(-2),
        started: minutesFromNow(-2),
        ended: minutesFromNow(-2),
        duration: 0.01,
      },
    ];
    const state = { tasks: tasks(), commands, finished: false };
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      const parsed = new URL(url, 'http://localhost');
      const method = init?.method ?? 'GET';
      const path = parsed.pathname.replace('/api/v1', '');
      if (path === '/auth') return new Response(JSON.stringify({ loggedIn: true }));
      if (path === '/health') return new Response('[]');
      if (path === '/system/task') return new Response(JSON.stringify(state.tasks));
      if (path === '/command' && method === 'GET') {
        if (state.finished) {
          state.commands = state.commands.map((command) =>
            command.status === 'started'
              ? { ...command, status: 'completed', message: 'Completed', ended: new Date().toISOString(), duration: 1.5 }
              : command
          );
        }
        return new Response(JSON.stringify(state.commands));
      }
      if (path === '/command' && method === 'POST') {
        const { name } = JSON.parse(String(init?.body)) as { name: string };
        const task = state.tasks.find((t) => t.taskName === name);
        const command: Command = {
          id: 8,
          name,
          commandName: task?.name ?? name,
          message: null,
          body: {},
          status: 'started',
          trigger: 'manual',
          queued: new Date().toISOString(),
          started: new Date().toISOString(),
          ended: null,
          duration: null,
        };
        state.commands = [command, ...state.commands];
        return new Response(JSON.stringify(command), { status: 201 });
      }
      return new Response(JSON.stringify({ message: 'not found' }), { status: 404 });
    });
    vi.stubGlobal('fetch', fetchMock);
    return {
      fetchMock,
      finish: () => {
        state.finished = true;
        state.tasks = state.tasks.map((task) =>
          task.taskName === 'RemoveOfflineBots'
            ? { ...task, lastExecution: new Date().toISOString(), lastStartTime: new Date().toISOString(), lastDuration: 1.5, nextExecution: minutesFromNow(20) }
            : task
        );
      },
    };
  }

  function renderAt(path: string) {
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={createMemoryRouter(ROUTES, { initialEntries: [path] })} />
      </QueryClientProvider>
    );
  }

  const rowOf = (name: string) => screen.getByText(name, { selector: 'td' }).closest('tr') as HTMLElement;

  it('lists the scheduled tasks as Sonarr', async () => {
    mockApi();
    renderAt('/system/tasks');

    expect(await screen.findByText('Remove Offline Bots', { selector: 'td' })).toBeTruthy();
    for (const header of ['Name', 'Interval', 'Last Execution', 'Last Duration', 'Next Execution']) {
      expect(screen.getAllByText(header).length).toBeGreaterThan(0);
    }
    expect(screen.getByText('Scheduled')).toBeTruthy();
    // the section, besides Activity › Queue in the sidebar
    expect(screen.getAllByText('Queue')).toHaveLength(2);

    const bots = within(rowOf('Remove Offline Bots'));
    expect(bots.getByText('20 minutes')).toBeTruthy();
    expect(bots.getByText('5 minutes ago')).toBeTruthy();
    expect(bots.getByText('00:00:00')).toBeTruthy();
    expect(bots.getByText('in 15 minutes')).toBeTruthy();
    expect(bots.getByRole('button', { name: 'Run Remove Offline Bots' })).toBeTruthy();

    // not run since XG started
    const backup = within(rowOf('Backup'));
    expect(backup.getByText('7 days')).toBeTruthy();
    expect(backup.getAllByText('-')).toHaveLength(2);
    expect(backup.getByText('in 3 days')).toBeTruthy();

    // no run now for a task XG does not run on demand
    expect(within(rowOf('Stats Sample')).queryByRole('button')).toBeNull();

    // the sidebar: Sonarr's order, then XG's Stats
    const system = screen.getAllByRole('link').map((link) => link.textContent);
    const order = ['Status', 'Tasks', 'Backup', 'Events', 'Log Files', 'Stats'].map((title) => system.indexOf(title));
    expect(order.every((index) => index >= 0)).toBe(true);
    expect([...order].sort((a, b) => a - b)).toEqual(order);
  });

  it('runs a task now with a spinner until it ends, and shows it in the queue', async () => {
    const { fetchMock, finish } = mockApi();
    renderAt('/system/tasks');

    const button = await screen.findByRole('button', { name: 'Run Remove Offline Bots' });
    fireEvent.click(button);

    await waitFor(() => expect(button.getAttribute('aria-disabled') === 'true' || (button as HTMLButtonElement).disabled).toBe(true));
    expect(button.querySelector('svg')?.getAttribute('class') ?? '').toMatch(/spinning/);
    const posts = fetchMock.mock.calls.filter(([url, init]) => String(url).endsWith('/command') && init?.method === 'POST');
    expect(posts).toHaveLength(1);
    expect(JSON.parse(String(posts[0][1]?.body))).toEqual({ name: 'RemoveOfflineBots' });
    // XG wants its header on every write
    expect((posts[0][1]?.headers as Record<string, string>)['X-Requested-With']).toBe('XDCCGetarr');

    // the run in the queue, newest first, started by hand
    const queued = await screen.findByText('Remove Offline Bots', { selector: 'span' });
    const row = within(queued.closest('tr') as HTMLElement);
    expect(row.getByTitle('Manual')).toBeTruthy();
    expect(row.getByTitle('Started')).toBeTruthy();
    const other = within(screen.getByText('Stats Sample', { selector: 'span' }).closest('tr') as HTMLElement);
    expect(other.getByTitle('Scheduled')).toBeTruthy();
    expect(other.getByTitle('Completed: Completed')).toBeTruthy();

    finish();
    // asked again every second while it runs: done, no spinner, the task's times new
    await waitFor(() => expect(row.getByTitle('Completed: Completed')).toBeTruthy(), { timeout: 4000 });
    expect(row.getByText('00:00:01')).toBeTruthy();
    await waitFor(() => expect(within(rowOf('Remove Offline Bots')).getByText('a few seconds ago')).toBeTruthy(), { timeout: 4000 });
    const again = within(rowOf('Remove Offline Bots')).getByRole('button', { name: 'Run Remove Offline Bots' });
    expect(again.querySelector('svg')?.getAttribute('class') ?? '').not.toMatch(/spinning/);
    expect(within(rowOf('Remove Offline Bots')).getByText('00:00:01')).toBeTruthy();
  });

  it('spins while a task runs that the queue does not hold', async () => {
    const { finish } = mockApi();
    // a scheduled run of Check Silent Bots, every minute: not in the queue
    const silent: Task = {
      id: 6,
      name: 'Check Silent Bots',
      taskName: 'CheckSilentBots',
      interval: 1,
      lastExecution: minutesFromNow(-1),
      lastStartTime: minutesFromNow(-1),
      lastDuration: 0.002,
      nextExecution: minutesFromNow(0),
      canRunNow: true,
      isRunning: true,
    };
    let running = true;
    const fetchMock = vi.mocked(fetch);
    const answer = fetchMock.getMockImplementation()!;
    fetchMock.mockImplementation(async (url, init) => {
      if (String(url).endsWith('/system/task')) {
        return new Response(JSON.stringify([...tasks(), { ...silent, isRunning: running }]));
      }
      return answer(url as string, init);
    });
    finish();
    renderAt('/system/tasks');

    const button = await screen.findByRole('button', { name: 'Run Check Silent Bots' });
    expect(button.querySelector('svg')?.getAttribute('class') ?? '').toMatch(/spinning/);
    expect(screen.queryByText('Check Silent Bots', { selector: 'span' })).toBeNull();

    // asked again every second while it runs
    running = false;
    await waitFor(
      () =>
        expect(
          screen.getByRole('button', { name: 'Run Check Silent Bots' }).querySelector('svg')?.getAttribute('class') ?? ''
        ).not.toMatch(/spinning/),
      { timeout: 4000 }
    );
  });

  it('says the times as moment does', () => {
    const now = Date.parse('2026-12-21T12:00:00Z');
    const at = (seconds: number) => new Date(now + seconds * 1000).toISOString();
    expect(fromNow(at(-10), now)).toBe('a few seconds ago');
    expect(fromNow(at(-50), now)).toBe('a minute ago');
    expect(fromNow(at(-5 * 60), now)).toBe('5 minutes ago');
    expect(fromNow(at(50 * 60), now)).toBe('in an hour');
    expect(fromNow(at(3 * 3600), now)).toBe('in 3 hours');
    expect(fromNow(at(-30 * 3600), now)).toBe('a day ago');
    expect(fromNow(at(7 * 86400), now)).toBe('in 7 days');
    expect(fromNow(null, now)).toBe('');

    expect(humanizeDuration(5)).toBe('5 minutes');
    expect(humanizeDuration(1)).toBe('1 minute');
    expect(humanizeDuration(60)).toBe('1 hour');
    expect(humanizeDuration(360)).toBe('6 hours');
    expect(humanizeDuration(1440)).toBe('1 day');
    expect(humanizeDuration(10080)).toBe('7 days');
    expect(humanizeDuration(5 / 60)).toBe('5 seconds');
  });
});
