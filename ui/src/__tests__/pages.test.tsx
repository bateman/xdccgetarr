import { QueryClientProvider } from '@tanstack/react-query';
import { act, configure, fireEvent, render, screen, within } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';
import { resetOptionsStores } from 'Helpers/Hooks/useOptionsStore';
import { resetPage } from 'Helpers/Hooks/usePage';
import { formatSpeed, percent } from 'Utilities/Number/format';
import formatBytes from 'Utilities/Number/formatBytes';

type Handler = (method: string, path: string, body?: unknown) => unknown;

// an answer that never comes: the change stays pending
const NEVER = Symbol('never');

function mockApi(handler: Handler) {
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const path = url.replace('/api/v1', '');
    const method = init?.method ?? 'GET';
    if (path === '/auth') return new Response(JSON.stringify({ loggedIn: true }), { status: 200 });
    const result = handler(method, path, init?.body ? JSON.parse(String(init.body)) : undefined);
    if (result === NEVER) return new Promise<Response>(() => {});
    if (result instanceof Response || result instanceof Promise) return result;
    return result === undefined
      ? new Response(JSON.stringify({ message: 'not found' }), { status: 404 })
      : new Response(JSON.stringify(result), { status: 200 });
  });
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

function renderRouter(router: ReturnType<typeof createMemoryRouter>) {
  return render(
    <QueryClientProvider client={createQueryClient()}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  );
}

function renderAt(path: string) {
  return renderRouter(createMemoryRouter(ROUTES, { initialEntries: [path] }));
}

// the router too, to read the URL the page wrote
function renderRouterAt(path: string) {
  const router = createMemoryRouter(ROUTES, { initialEntries: [path] });
  renderRouter(router);
  return router;
}

const packet = {
  guid: 'p1', botGuid: 'b1', botName: 'EX|Film|01', channelName: '#example', serverName: 'irc.example.org',
  id: 7, name: 'Example.2026.mkv', size: 1073741824, enabled: false, connected: true, downloading: false,
};

// the table options and pages live as long as the app, and in localStorage
afterEach(() => {
  vi.unstubAllGlobals();
  window.localStorage.clear();
  resetOptionsStores();
  resetPage('queue');
  resetPage('history');
  resetPage('events');
});

// the requests to a route, as a URL to read the parameters from
function requests(fetchMock: ReturnType<typeof mockApi>, route: string, method = 'GET') {
  return fetchMock.mock.calls
    .filter(([url, init]) => String(url).startsWith(`/api/v1${route}`) && (init?.method ?? 'GET') === method)
    .map(([url]) => new URL(String(url), 'http://localhost'));
}

describe('SearchPage', () => {
  // a search waits for the typing to pause (300 ms) before it asks: more time than
  // the 1 s default when the whole suite runs at once
  beforeAll(() => configure({ asyncUtilTimeout: 3000 }));
  afterAll(() => configure({ asyncUtilTimeout: 1000 }));

  const other = { ...packet, guid: 'p2', id: 8, name: 'Example.2025.mkv', size: 2147483648 };
  const packets = (records: unknown[]) => ({ page: 1, pageSize: 50, totalRecords: records.length, records });
  const release = (guid: string, title: string, size: number, age: number | null) => ({
    guid, title, size, botName: 'EX|Film|01', channelName: '#example', serverName: 'irc.example.org', packetId: 7, age,
  });
  const type = async (value: string) =>
    fireEvent.change(await screen.findByLabelText('Search term'), { target: { value } });
  const row = (name: string) => screen.getByText(name).closest('tr') as HTMLElement;
  // the only one: getByRole fails on two. The sidebar's Search is a link
  const searchButton = () => screen.getByRole('button', { name: 'Search' }) as HTMLButtonElement;
  // what a browser does on Enter in the box
  const pressEnter = () => fireEvent.submit(screen.getByRole('search'));
  // a link or a reload with ?mode=networks asks nothing until the button is pressed
  const askFromLink = async () => {
    await screen.findByText('Press Search to look on the networks.');
    fireEvent.click(searchButton());
  };

  it('shows what it can do until a term is typed', async () => {
    const fetchMock = mockApi(() => undefined);
    renderAt('/');
    expect(await screen.findByText(/Known files are listed as you type/)).toBeTruthy();
    expect(screen.getByRole('heading').textContent).toContain('XDCC · Search');
    expect(searchButton().disabled).toBe(true);
    expect(requests(fetchMock, '/packets')).toHaveLength(0);
  });

  it('searches the known packets as the term is typed, and starts a download', async () => {
    const fetchMock = mockApi((method, path) => {
      if (method === 'GET' && path.startsWith('/packets?')) return packets([packet]);
      if (method === 'PUT' && path === '/packets/p1') return packet;
      return undefined;
    });
    const router = renderRouterAt('/');
    await type('example 2026');
    // once the typing pauses, and only then
    expect(requests(fetchMock, '/packets')).toHaveLength(0);
    expect(await screen.findByText('Example.2026.mkv')).toBeTruthy();
    const [search] = requests(fetchMock, '/packets');
    expect(search.searchParams.get('term')).toBe('example 2026');
    expect(search.searchParams.get('offline')).toBe('false');
    expect(router.state.location.search).toBe('?term=example+2026');
    expect(screen.getByText('1 Result')).toBeTruthy();
    expect(within(row('Example.2026.mkv')).getByText('EX|Film|01 #7 · #example (irc.example.org)')).toBeTruthy();
    expect(screen.getByText('1 GiB')).toBeTruthy();
    const headers = [...document.querySelectorAll('thead th')].map((th) => th.textContent);
    expect(headers.slice(0, 3)).toEqual(['Release', 'Age', 'Size']);

    const before = requests(fetchMock, '/packets').length;
    fireEvent.click(screen.getByTitle('Add to download queue'));
    await vi.waitFor(() => expect(requests(fetchMock, '/packets/p1', 'PUT')).toHaveLength(1));
    // the packets again, for the icon of the one now queued
    await vi.waitFor(() => expect(requests(fetchMock, '/packets').length).toBeGreaterThan(before));
    expect(await screen.findByTitle('Added to download queue')).toBeTruthy();
  });

  it('starts, and fails, the download of one row only', async () => {
    mockApi((method, path) => {
      if (method === 'GET' && path.startsWith('/packets?')) return packets([packet, other]);
      if (method === 'PUT' && path === '/packets/p1') return NEVER;
      if (method === 'PUT' && path === '/packets/p2') {
        return new Response(JSON.stringify({ message: 'Unknown packet' }), { status: 404 });
      }
      return undefined;
    });
    renderAt('/?term=example');
    const button = (name: string) => within(row(name)).getByRole('button') as HTMLButtonElement;
    await screen.findByText('Example.2026.mkv');

    fireEvent.click(button('Example.2026.mkv'));
    await vi.waitFor(() => expect(button('Example.2026.mkv').disabled).toBe(true));
    expect(button('Example.2025.mkv').disabled).toBe(false);

    fireEvent.click(button('Example.2025.mkv'));
    // the error on its own row, as Sonarr's release
    await vi.waitFor(() => expect(button('Example.2025.mkv').getAttribute('title')).toBe('Unknown packet'));
    expect(button('Example.2026.mkv').disabled).toBe(true);
  });

  it('shows the packets of offline bots when the filter asks for them', async () => {
    const offline = { ...other, connected: false };
    const fetchMock = mockApi((method, path) => {
      if (method !== 'GET' || !path.startsWith('/packets?')) return undefined;
      return path.includes('offline=true') ? packets([packet, offline]) : packets([packet]);
    });
    renderAt('/?term=example');
    await screen.findByText('Example.2026.mkv');
    expect(screen.queryByText('Offline')).toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'Filter' }));
    fireEvent.click(await screen.findByText('All'));
    expect(await screen.findByText('Example.2025.mkv')).toBeTruthy();
    expect(within(row('Example.2025.mkv')).getByText('Offline')).toBeTruthy();
    expect(within(row('Example.2026.mkv')).queryByText('Offline')).toBeNull();
    expect(requests(fetchMock, '/packets').at(-1)?.searchParams.get('offline')).toBe('true');
  });

  describe('saved searches', () => {
    const saved = [
      { guid: 'q1', name: 'example 2026', size: 0 },
      { guid: 'q2', name: 'example 2026', size: 1073741824 },
    ];
    const savedApi = (list: unknown[]) => (method: string, path: string, body?: unknown) => {
      if (method === 'GET' && path === '/searches') return list;
      if (method === 'GET' && path.startsWith('/packets?')) return packets([packet]);
      if (method === 'POST' && path === '/searches') return { guid: 'q9', ...(body as object) };
      if (method === 'PUT' && path === '/searches/q1') return { guid: 'q1', ...(body as object) };
      if (method === 'DELETE' && path === '/searches/q1') return new Response(null, { status: 204 });
      return undefined;
    };
    const openFilter = async () => {
      fireEvent.click(await screen.findByRole('button', { name: 'Filter' }));
      return screen.findByRole('menu');
    };

    it('are the custom filters of the menu, also before a term is typed, and run with their size', async () => {
      const fetchMock = mockApi(savedApi(saved));
      const router = renderRouterAt('/');
      let menu = await openFilter();
      // the size tells two of a term apart
      expect(within(menu).getByRole('menuitemradio', { name: 'example 2026' })).toBeTruthy();
      fireEvent.click(await within(menu).findByRole('menuitemradio', { name: 'example 2026 (> 1 GiB)' }));

      expect(await screen.findByText('1 Result · Larger than 1 GiB')).toBeTruthy();
      expect(router.state.location.search).toBe('?term=example+2026&size=1073741824');
      expect((screen.getByLabelText('Search term') as HTMLInputElement).value).toBe('example 2026');
      expect(requests(fetchMock, '/packets').at(-1)?.searchParams.get('size')).toBe('1073741824');

      // the one on the page is checked, next to the bots filter
      menu = await openFilter();
      expect(within(menu).getByRole('menuitemradio', { name: 'example 2026 (> 1 GiB)' }).getAttribute('aria-checked')).toBe('true');
      expect(within(menu).getByRole('menuitemradio', { name: 'example 2026' }).getAttribute('aria-checked')).toBe('false');
      expect(within(menu).getByRole('menuitemradio', { name: 'Exclude Offline Bots' }).getAttribute('aria-checked')).toBe('true');
      fireEvent.keyDown(menu, { key: 'Escape' });

      // typing is a new search, of any size
      await type('example 2026 1080p');
      await vi.waitFor(() => expect(router.state.location.search).toBe('?term=example+2026+1080p'));
      expect(await screen.findByText('1 Result')).toBeTruthy();
      expect(requests(fetchMock, '/packets').at(-1)?.searchParams.get('size')).toBeNull();
    });

    it('saves the search on the page from Custom Filters, with a size', async () => {
      const fetchMock = mockApi(savedApi([]));
      const router = renderRouterAt('/?term=example+2026');
      await screen.findByText('Example.2026.mkv');
      fireEvent.click(within(await openFilter()).getByText('Custom Filters'));

      // none yet: the builder at once, with the term of the page
      const dialog = await screen.findByRole('dialog');
      expect(within(dialog).getByText('Custom Filter')).toBeTruthy();
      expect((within(dialog).getByLabelText('Term') as HTMLInputElement).value).toBe('example 2026');
      const sizeInput = within(dialog).getByLabelText('Larger Than');
      fireEvent.change(sizeInput, { target: { value: '700 megs' } });
      expect(within(dialog).getByText('A size, e.g. 700 MB or 1.5 GB')).toBeTruthy();
      expect((within(dialog).getByRole('button', { name: 'Save' }) as HTMLButtonElement).disabled).toBe(true);
      fireEvent.change(sizeInput, { target: { value: '700 MB' } });
      fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));

      await vi.waitFor(() => expect(bodies(fetchMock, '/searches', 'POST')).toEqual([{ name: 'example 2026', size: 734003200 }]));
      // closed, and the saved one runs
      await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
      expect(router.state.location.search).toBe('?term=example+2026&size=734003200');
    });

    it('edits and removes saved searches in Custom Filters, as Sonarr its custom filters', async () => {
      const fetchMock = mockApi(savedApi(saved));
      renderAt('/');
      fireEvent.click(within(await openFilter()).getByText('Custom Filters'));
      let dialog = await screen.findByRole('dialog');
      expect(within(dialog).getByText('Custom Filters')).toBeTruthy();
      expect(within(dialog).getByText('example 2026 (> 1 GiB)')).toBeTruthy();

      fireEvent.click(within(dialog).getByLabelText('Edit Custom Filter, example 2026'));
      dialog = await screen.findByRole('dialog');
      const term = within(dialog).getByLabelText('Term') as HTMLInputElement;
      expect(term.value).toBe('example 2026');
      // a term is required
      fireEvent.change(term, { target: { value: ' ' } });
      fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
      expect(within(dialog).getByText('Term is required')).toBeTruthy();
      fireEvent.change(term, { target: { value: 'example 2027' } });
      fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
      // the size untouched: its bytes, not the rounded text
      await vi.waitFor(() => expect(bodies(fetchMock, '/searches/q1', 'PUT')).toEqual([{ name: 'example 2027', size: 0 }]));
      await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

      fireEvent.click(within(await openFilter()).getByText('Custom Filters'));
      dialog = await screen.findByRole('dialog');
      fireEvent.click(within(dialog).getByLabelText('Remove Custom Filter, example 2026'));
      await vi.waitFor(() =>
        expect(requests(fetchMock, '/searches', 'DELETE').map((url) => url.pathname)).toEqual(['/api/v1/searches/q1'])
      );
      // back to the list from the builder
      fireEvent.click(within(dialog).getByText('Add Custom Filter'));
      fireEvent.click(within(await screen.findByRole('dialog')).getByText('Cancel'));
      expect(within(await screen.findByRole('dialog')).getByText('Add Custom Filter')).toBeTruthy();
    });
  });

  it('sorts the known packets through XG, the age by when the bot started to offer them', async () => {
    const fetchMock = mockApi((method, path) =>
      method === 'GET' && path.startsWith('/packets?') ? packets([packet]) : undefined
    );
    renderAt('/?term=example');
    await screen.findByText('Example.2026.mkv');
    fireEvent.click(screen.getByText('Age'));
    // the youngest first: the latest lastUpdated
    await vi.waitFor(() => {
      const last = requests(fetchMock, '/packets').at(-1);
      expect(last?.searchParams.get('sortKey')).toBe('lastUpdated');
      expect(last?.searchParams.get('sortDirection')).toBe('descending');
    });
  });

  it('asks the networks only when told to, grabs a release, and shows a failed second ask above the rows', async () => {
    let asked = 0;
    let answerSecond: (response: Response) => void = () => undefined;
    const fetchMock = mockApi((method, path) => {
      if (method === 'GET' && path.startsWith('/packets?')) return packets([]);
      if (method === 'GET' && path.startsWith('/release?')) {
        asked += 1;
        // the second ask: XG restarting behind the proxy, when the test says so
        return asked === 1
          ? [release('p1', 'Example.2026.mkv', 1, 7200)]
          : new Promise<Response>((resolve) => (answerSecond = resolve));
      }
      if (method === 'POST' && path === '/release') return packet;
      return undefined;
    });
    const router = renderRouterAt('/');
    await type('example');
    expect(await screen.findByText("Couldn't find any results for 'example'")).toBeTruthy();
    // a known packet of an offline bot may be what the user looks for
    expect(
      screen.getByText('No known files match. Press Search to look on the networks too. The filter hides files of offline bots.')
    ).toBeTruthy();
    expect(requests(fetchMock, '/release')).toHaveLength(0);

    fireEvent.click(searchButton());
    expect(await screen.findByText('Example.2026.mkv')).toBeTruthy();
    expect(router.state.location.search).toBe('?term=example&mode=networks');
    expect(screen.getByText('2 hours')).toBeTruthy();

    fireEvent.click(screen.getByTitle('Add to download queue'));
    expect(await screen.findByTitle('Added to download queue')).toBeTruthy();
    expect(requests(fetchMock, '/release', 'POST')).toHaveLength(1);

    // every press asks again; the rows, and what was grabbed, stay meanwhile
    fireEvent.click(searchButton());
    await vi.waitFor(() => expect(requests(fetchMock, '/release')).toHaveLength(2));
    await vi.waitFor(() => expect(searchButton().disabled).toBe(true));
    expect(screen.getByText('Example.2026.mkv')).toBeTruthy();
    expect(screen.getByTitle('Added to download queue')).toBeTruthy();

    await act(async () => answerSecond(new Response('', { status: 502, statusText: 'Bad Gateway' })));
    expect(await screen.findByText('Bad Gateway')).toBeTruthy();
    expect(screen.getByText('Example.2026.mkv')).toBeTruthy();
    expect(searchButton().disabled).toBe(false);
    expect(requests(fetchMock, '/release')).toHaveLength(2);
  });

  it('asks the networks on Enter: once, for the text in the box, and not for a too short one', async () => {
    const fetchMock = mockApi((method, path) => {
      if (method === 'GET' && path.startsWith('/packets?')) return packets([]);
      if (method === 'GET' && path.startsWith('/release?')) return NEVER;
      return undefined;
    });
    const router = renderRouterAt('/');
    await type('e');
    pressEnter();
    expect(router.state.location.search).toBe('');
    expect(requests(fetchMock, '/release')).toHaveLength(0);

    // before the typing pause ends, and again while the search runs
    await type('example 2026');
    pressEnter();
    await vi.waitFor(() => expect(searchButton().disabled).toBe(true));
    pressEnter();
    expect(router.state.location.search).toBe('?term=example+2026&mode=networks');
    expect(requests(fetchMock, '/release').map((url) => url.searchParams.get('term'))).toEqual(['example 2026']);
  });

  it('lists the known files again when Enter is followed at once by the text from before', async () => {
    mockApi((method, path) => {
      if (method === 'GET' && path.startsWith('/packets?')) return packets([packet]);
      if (method === 'GET' && path.startsWith('/release?')) return NEVER;
      return undefined;
    });
    const router = renderRouterAt('/?term=example');
    await screen.findByText('Example.2026.mkv');
    await type('examples');
    pressEnter();
    await type('example');
    expect(await screen.findByText('Example.2026.mkv')).toBeTruthy();
    expect(router.state.location.search).toBe('?term=example');
  });

  it('asks the networks once per press: a failed ask is not repeated by itself', async () => {
    const fetchMock = mockApi((method, path) =>
      method === 'GET' && path.startsWith('/release?')
        ? new Response(JSON.stringify({ message: 'xdcc.eu did not answer' }), { status: 500 })
        : undefined
    );
    renderAt('/?term=example&mode=networks');
    await askFromLink();
    // with the app's retries the error would come after two more asks, seconds later
    expect(await screen.findByText('xdcc.eu did not answer')).toBeTruthy();
    expect(requests(fetchMock, '/release')).toHaveLength(1);
  });

  it('searches the known packets again once the term changes', async () => {
    const fetchMock = mockApi((method, path) => {
      if (method === 'GET' && path.startsWith('/release?')) return [release('p1', 'Example.2026.mkv', 1, 60)];
      if (method === 'GET' && path.startsWith('/packets?')) return packets([other]);
      return undefined;
    });
    const router = renderRouterAt('/?term=example&mode=networks');
    expect(await screen.findByText('Press Search to look on the networks.')).toBeTruthy();
    expect(requests(fetchMock, '/release')).toHaveLength(0);
    await askFromLink();
    expect(await screen.findByText('Example.2026.mkv')).toBeTruthy();
    expect((screen.getByLabelText('Search term') as HTMLInputElement).value).toBe('example');
    expect(requests(fetchMock, '/release')).toHaveLength(1);

    await type('example 2025');
    expect(await screen.findByText('Example.2025.mkv')).toBeTruthy();
    expect(router.state.location.search).toBe('?term=example+2025');

    // the clear button empties the box, the URL and the results
    fireEvent.click(screen.getByLabelText('Clear search'));
    expect(await screen.findByText(/Known files are listed as you type/)).toBeTruthy();
    await vi.waitFor(() => expect(router.state.location.search).toBe(''));
  });

  it('follows the URL when Back or a link changes it, and does not undo it', async () => {
    mockApi((method, path) => {
      if (method === 'GET' && path.startsWith('/release?')) return [release('p1', 'Example.2026.mkv', 1, 60)];
      if (method === 'GET' && path.startsWith('/packets?')) return packets(path.includes('2025') ? [other] : [packet]);
      return undefined;
    });
    const router = renderRouterAt('/');
    const box = () => screen.getByLabelText('Search term') as HTMLInputElement;
    // longer than the typing pause: a term put back by mistake would be in the URL by then
    const pause = () => act(() => new Promise((resolve) => setTimeout(resolve, 400)));
    await type('example');
    await screen.findByText('Example.2026.mkv');
    fireEvent.click(searchButton());
    await vi.waitFor(() => expect(router.state.location.search).toBe('?term=example&mode=networks'));
    await type('example 2025');
    expect(await screen.findByText('Example.2025.mkv')).toBeTruthy();

    // every URL the router shows from here: none with the term typed before Back
    const shown: string[] = [];
    router.subscribe((state) => shown.push(state.location.search));

    // Back: the known packets of the term before
    await act(() => router.navigate(-1));
    await vi.waitFor(() => expect(box().value).toBe('example'));
    await pause();
    expect(shown).not.toContain('?term=example+2025');
    expect(router.state.location.search).toBe('?term=example');
    expect(await screen.findByText('Example.2026.mkv')).toBeTruthy();

    // the sidebar's link to the search: an empty box
    await act(() => router.navigate('/'));
    await vi.waitFor(() => expect(box().value).toBe(''));
    await pause();
    expect(shown.slice(-1)).toEqual(['']);
    expect(shown.filter((search) => search !== '' && search !== '?term=example')).toEqual([]);
    expect(router.state.location.search).toBe('');
    expect(screen.getByText(/Known files are listed as you type/)).toBeTruthy();
  });

  it('sorts and filters what the networks found', async () => {
    mockApi((method, path) =>
      method === 'GET' && path.startsWith('/release?')
        ? [release('a', 'Example.A.mkv', 3, 60), release('b', 'Example.B.mkv', 1, null), release('c', 'Other.C.mkv', 2, 600)]
        : undefined
    );
    renderAt('/?term=example&mode=networks');
    await askFromLink();
    await screen.findByText('Example.A.mkv');
    const titles = () => [...document.querySelectorAll('tbody tr')].map((tr) => tr.querySelector('td')?.firstChild?.textContent);
    // XG's order until a column is picked
    expect(titles()).toEqual(['Example.A.mkv', 'Example.B.mkv', 'Other.C.mkv']);
    fireEvent.click(screen.getByText('Size'));
    expect(titles()).toEqual(['Example.B.mkv', 'Other.C.mkv', 'Example.A.mkv']);
    // an age XG does not know goes last
    fireEvent.click(screen.getByText('Age'));
    expect(titles()).toEqual(['Example.A.mkv', 'Other.C.mkv', 'Example.B.mkv']);
    expect(screen.getByText('3 Results')).toBeTruthy();

    fireEvent.change(screen.getByLabelText('Filter releases by title'), { target: { value: 'example.' } });
    expect(titles()).toEqual(['Example.A.mkv', 'Example.B.mkv']);
    expect(screen.getByText('Some results are hidden by the applied filter')).toBeTruthy();
    fireEvent.change(screen.getByLabelText('Filter releases by title'), { target: { value: 'nothing' } });
    expect(screen.getByText('All results are hidden by the applied filter')).toBeTruthy();
  });

  it('says so when the networks have nothing, or the search fails', async () => {
    mockApi((_method, path) => {
      if (path.startsWith('/release?term=nothing')) return [];
      if (path.startsWith('/packets?')) return new Response(JSON.stringify({ message: 'term is too short' }), { status: 400 });
      return undefined;
    });
    renderAt('/?term=nothing&mode=networks');
    await askFromLink();
    expect(await screen.findByText("Couldn't find any results for 'nothing'")).toBeTruthy();
    expect(screen.getByText('No bot on the networks has it.')).toBeTruthy();

    await type('broken');
    expect(await screen.findByText('Failed to load search results, please try again.')).toBeTruthy();
    expect(screen.getByText('term is too short')).toBeTruthy();
  });
});

describe('QueuePage', () => {
  it('shows progress, speed and who asked for it', async () => {
    mockApi((method, path) =>
      method === 'GET' && path === '/files'
        ? [{
            guid: 'f1', name: 'Example.2026.mkv', size: 1000, currentSize: 250, speed: 2048, timeMissing: 90,
            botName: 'EX|Film|01', state: 'downloading', arrJob: { nzoId: 'x', category: 'radarr' },
          }]
        : undefined
    );
    renderAt('/activity/queue');
    expect(await screen.findByText('Example.2026.mkv')).toBeTruthy();
    expect(screen.getByText('radarr')).toBeTruthy();
    expect(screen.getByText('2.0 KiB/s')).toBeTruthy();
    // the total only; what is left in the time's tooltip, as Sonarr's
    expect(screen.getByText('1000 B')).toBeTruthy();
    expect(screen.getByText('00:01:30').getAttribute('title')).toBe('750 B / 1000 B');
    expect(screen.getByTitle('Downloading')).toBeTruthy();
    expect(screen.getByRole('meter').closest('[title]')?.getAttribute('title')).toBe('25.0%');
    // Sonarr's column order: status, name, for, bot, size, speed, time left, progress
    const headers = [...document.querySelectorAll('thead th')].map((th) => th.textContent);
    expect(headers.slice(2, 9)).toEqual(['Name', 'For', 'Bot', 'Size', 'Speed', 'Time Left', 'Progress']);
  });

  const files = [
    { guid: 'f1', name: 'Example.2026.mkv', size: 1000, currentSize: 250, speed: 2048, timeMissing: 90, botName: 'EX|Film|01', state: 'downloading' },
    { guid: 'f2', name: 'Example.Show.1x05.mkv', size: 1000, currentSize: 0, speed: 0, timeMissing: 0, botName: 'EX|Serie|01', state: 'incomplete' },
  ];

  it('removes a download only after the modal confirms it', async () => {
    const fetchMock = mockApi((method, path) => {
      if (method === 'GET' && path === '/files') return files;
      if (method === 'DELETE' && path === '/files/f1') return {};
      return undefined;
    });
    const deletes = () => fetchMock.mock.calls.filter(([, init]) => init?.method === 'DELETE');
    renderAt('/activity/queue');
    // a time not known yet, and a file that waits
    expect(await screen.findByText('-')).toBeTruthy();
    expect(screen.getByTitle('Queued')).toBeTruthy();

    fireEvent.click(screen.getByLabelText('Remove Example.2026.mkv from queue'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Remove - Example.2026.mkv')).toBeTruthy();
    expect(within(dialog).getByText("Are you sure you want to remove 'Example.2026.mkv' from the queue?")).toBeTruthy();
    fireEvent.click(within(dialog).getByText('Close'));
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(deletes()).toHaveLength(0);

    fireEvent.click(screen.getByLabelText('Remove Example.2026.mkv from queue'));
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Remove' }));
    await vi.waitFor(() => expect(deletes().map(([url]) => url)).toEqual(['/api/v1/files/f1']));
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('spins only the row being removed', async () => {
    mockApi((method, path) => {
      if (method === 'GET' && path === '/files') return files;
      if (method === 'DELETE' && path === '/files/f1') return NEVER;
      return undefined;
    });
    renderAt('/activity/queue');
    const button = (name: string) => screen.getByLabelText(`Remove ${name} from queue`) as HTMLButtonElement;
    fireEvent.click(await screen.findByLabelText('Remove Example.2026.mkv from queue'));
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Remove' }));
    await vi.waitFor(() => expect(button('Example.2026.mkv').disabled).toBe(true));
    expect(button('Example.Show.1x05.mkv').disabled).toBe(false);
  });

  it('says so when the queue is empty', async () => {
    mockApi((method, path) => (method === 'GET' && path === '/files' ? [] : undefined));
    renderAt('/activity/queue');
    expect(await screen.findByText('Queue is empty')).toBeTruthy();
    expect(screen.getByText('Activity ·')).toBeTruthy();
  });

  const three = [
    ...files,
    { guid: 'f3', name: 'Example.Show.1x06.mkv', size: 1000, currentSize: 500, speed: 0, timeMissing: 0, botName: 'EX|Serie|01', state: 'downloading' },
  ];
  const checkbox = (name: string) =>
    within(screen.getByText(name).closest('tr') as HTMLElement).getByLabelText('Select row') as HTMLInputElement;

  it('removes the selected downloads only after the modal confirms it', async () => {
    const fetchMock = mockApi((method, path) => {
      if (method === 'GET' && path === '/files') return three;
      if (method === 'DELETE') return {};
      return undefined;
    });
    renderAt('/activity/queue');
    await screen.findByText('Example.2026.mkv');
    const removeSelected = () => screen.getByTitle('Remove Selected') as HTMLButtonElement;
    expect(removeSelected().disabled).toBe(true);

    fireEvent.click(checkbox('Example.2026.mkv'));
    fireEvent.click(checkbox('Example.Show.1x06.mkv'));
    expect(removeSelected().disabled).toBe(false);
    fireEvent.click(removeSelected());
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Remove Selected Items')).toBeTruthy();
    expect(within(dialog).getByText('Are you sure you want to remove 2 items from the queue?')).toBeTruthy();
    fireEvent.click(within(dialog).getByText('Close'));
    expect(requests(fetchMock, '/files', 'DELETE')).toHaveLength(0);
    // still selected after Close
    expect(checkbox('Example.2026.mkv').checked).toBe(true);

    fireEvent.click(removeSelected());
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Remove' }));
    await vi.waitFor(() =>
      expect(requests(fetchMock, '/files', 'DELETE').map((url) => url.pathname).sort()).toEqual(['/api/v1/files/f1', '/api/v1/files/f3'])
    );
    expect(checkbox('Example.Show.1x05.mkv').checked).toBe(false);
  });

  it('shows a failed removal of the selection, not only the last one', async () => {
    mockApi((method, path) => {
      if (method === 'GET' && path === '/files') return three;
      // the first DELETE fails, the last one succeeds
      if (method === 'DELETE' && path === '/files/f3') return {};
      return undefined;
    });
    renderAt('/activity/queue');
    await screen.findByText('Example.2026.mkv');
    fireEvent.click(checkbox('Example.2026.mkv'));
    fireEvent.click(checkbox('Example.Show.1x06.mkv'));
    fireEvent.click(screen.getByTitle('Remove Selected'));
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Remove' }));
    expect(await screen.findByText(/Could not remove the download/)).toBeTruthy();
  });

  it('selects all rows, and a range with shift', async () => {
    mockApi((method, path) => (method === 'GET' && path === '/files' ? three : undefined));
    renderAt('/activity/queue');
    await screen.findByText('Example.2026.mkv');
    const selectAll = screen.getByLabelText('Select All') as HTMLInputElement;

    fireEvent.click(selectAll);
    expect(three.every((file) => checkbox(file.name).checked)).toBe(true);
    fireEvent.click(screen.getByTitle('Remove Selected'));
    expect(within(await screen.findByRole('dialog')).getByText('Are you sure you want to remove 3 items from the queue?')).toBeTruthy();
    fireEvent.click(within(screen.getByRole('dialog')).getByText('Close'));

    fireEvent.click(selectAll);
    expect(three.some((file) => checkbox(file.name).checked)).toBe(false);
    // the first, then the last with shift: the one between too
    fireEvent.click(checkbox('Example.2026.mkv'));
    fireEvent.click(checkbox('Example.Show.1x06.mkv'), { shiftKey: true });
    expect(three.every((file) => checkbox(file.name).checked)).toBe(true);
  });

  it('stops refreshing while a row is selected', async () => {
    // only the polling's clock: the answers still come at once
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });

    try {
      const fetchMock = mockApi((method, path) => (method === 'GET' && path === '/files' ? three : undefined));
      renderAt('/activity/queue');
      await screen.findByText('Example.2026.mkv');
      const reads = () => requests(fetchMock, '/files').length;
      const wait = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));

      let before = reads();
      await wait(4100);
      expect(reads()).toBeGreaterThan(before);

      fireEvent.click(checkbox('Example.2026.mkv'));
      before = reads();
      await wait(10000);
      expect(reads()).toBe(before);

      // and again once nothing is selected
      fireEvent.click(checkbox('Example.2026.mkv'));
      await wait(4100);
      expect(reads()).toBeGreaterThan(before);
    } finally {
      vi.useRealTimers();
    }
  });

  it('hides a column from the table options', async () => {
    mockApi((method, path) => (method === 'GET' && path === '/files' ? files : undefined));
    renderAt('/activity/queue');
    expect(await screen.findByText('EX|Film|01')).toBeTruthy();

    fireEvent.click(screen.getByTitle('Options'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Table Options')).toBeTruthy();
    expect((within(dialog).getByLabelText('Page Size') as HTMLInputElement).value).toBe('20');
    fireEvent.click(within(dialog).getByText('Bot').closest('label')?.querySelector('input') as HTMLInputElement);
    expect(screen.queryByText('EX|Film|01')).toBeNull();
    expect([...document.querySelectorAll('thead th')].map((th) => th.textContent)).not.toContain('Bot');
    // the status and actions columns stay
    expect((within(dialog).getByText('Status').closest('label')?.querySelector('input') as HTMLInputElement).disabled).toBe(true);
    // and the choice is kept for the next visit
    expect(window.localStorage.getItem('xdccgetarr_queue_options')).toContain('"name":"botName","isVisible":false');
  });

  it('moves a column from the table options, in the header and the rows, kept for the next visit', async () => {
    mockApi((method, path) => (method === 'GET' && path === '/files' ? files : undefined));
    renderAt('/activity/queue');
    expect(await screen.findByText('EX|Film|01')).toBeTruthy();

    fireEvent.click(screen.getByTitle('Options'));
    const dialog = await screen.findByRole('dialog');
    // the move menu of the handle, as Sonarr's: a drag from the keyboard too
    fireEvent.click(within(dialog).getByRole('button', { name: 'Move Bot' }));
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Move Bot up' }));

    const headers = [...document.querySelectorAll('thead th')].map((th) => th.textContent);
    expect(headers.slice(2, 5)).toEqual(['Name', 'Bot', 'For']);
    // the cells follow, under their headers
    const cells = [...document.querySelectorAll('tbody tr:first-child td')].map((td) => td.textContent);
    expect(cells[headers.indexOf('Bot')]).toMatch(/^EX\|/);
    expect(cells[headers.indexOf('For')]).toBe('manual');
    const saved = JSON.parse(window.localStorage.getItem('xdccgetarr_queue_options')!);
    expect(saved.columns.map((column: { name: string }) => column.name).slice(0, 4)).toEqual(['status', 'name', 'botName', 'category']);
  });

  it('sorts the files and pages them', async () => {
    const many = Array.from({ length: 25 }, (_, i) => ({
      guid: `g${i}`, name: `File.${String(i).padStart(2, '0')}.mkv`, size: 1000 + i, currentSize: 0, speed: 0, timeMissing: 0, botName: 'EX|Film|01', state: 'incomplete',
    }));
    mockApi((method, path) => (method === 'GET' && path === '/files' ? many : undefined));
    renderAt('/activity/queue');
    // XG's order, 20 to a page
    expect(await screen.findByText('File.00.mkv')).toBeTruthy();
    expect(screen.queryByText('File.20.mkv')).toBeNull();
    expect(screen.getByText('Total records: 25')).toBeTruthy();

    fireEvent.click(screen.getByText('Size'));
    fireEvent.click(screen.getByText('Size'));
    // the biggest first
    expect(document.querySelector('tbody tr')?.textContent).toContain('File.24.mkv');
    fireEvent.click(screen.getByLabelText('Go to next page'));
    expect(screen.getByText('File.00.mkv')).toBeTruthy();
    expect(screen.queryByText('File.24.mkv')).toBeNull();
  });
});

describe('format', () => {
  it('formats sizes as Sonarr, speeds and percentages', () => {
    expect(formatBytes(512)).toBe('512 B');
    expect(formatBytes(1536)).toBe('1.5 KiB');
    expect(formatBytes(1574000000)).toBe('1.5 GiB');
    expect(formatBytes(0)).toBe('0 B');
    expect(formatBytes('x')).toBe('');
    // a speed always has its decimal: the column would change its width without it
    expect(formatSpeed(2048)).toBe('2.0 KiB/s');
    expect(formatSpeed(333824)).toBe('326.0 KiB/s');
    expect(formatSpeed(334233)).toBe('326.4 KiB/s');
    expect(formatSpeed(1048570)).toBe('1.0 MiB/s');
    expect(formatSpeed(0)).toBe('');
    expect(percent(5, 0)).toBe(0);
    expect(percent(50, 40)).toBe(100);
  });
});

describe('packet columns', () => {
  it('sort only by keys the API accepts, the age the other way round', async () => {
    const { packetColumns, packetSort, PACKET_SORT_KEYS } = await import('Search/KnownPackets');
    const sortable = packetColumns.filter((c) => c.isSortable).map((c) => c.name);
    expect(sortable.length).toBeGreaterThan(0);
    sortable.forEach((name) => expect(PACKET_SORT_KEYS).toContain(packetSort(name, 'ascending').sortKey));
    expect(packetSort('age', 'ascending')).toEqual({ sortKey: 'lastUpdated', sortDirection: 'descending' });
    expect(packetSort('size', 'descending')).toEqual({ sortKey: 'size', sortDirection: 'descending' });
  });
});

describe('parseSize', () => {
  it('reads sizes with binary units as Sonarr, empty for any', async () => {
    const { parseSize } = await import('Search/SavedSearchModalContent');
    expect(parseSize('')).toBe(0);
    expect(parseSize(' 734003200 ')).toBe(734003200);
    expect(parseSize('700 MB')).toBe(734003200);
    expect(parseSize('700MiB')).toBe(734003200);
    expect(parseSize('1.5 GB')).toBe(1610612736);
    expect(parseSize('1,5g')).toBe(1610612736);
    expect(parseSize('2 kb')).toBe(2048);
    expect(parseSize('-1')).toBeNull();
    expect(parseSize('700 megs')).toBeNull();
    expect(parseSize('99999999 TB')).toBeNull();
  });
});

describe('formatAge', () => {
  it('writes minutes under 2 hours, hours under 2 days, else days, as Sonarr', async () => {
    const { default: formatAge } = await import('Utilities/Number/formatAge');
    expect(formatAge(90)).toBe('2 minutes');
    expect(formatAge(5400)).toBe('90 minutes');
    expect(formatAge(9000)).toBe('2.5 hours');
    expect(formatAge(3 * 86400)).toBe('3 days');
    expect(formatAge(null)).toBe('');
  });
});

describe('HistoryPage', () => {
  const now = new Date();
  const jobs = [
    { id: 3, nzoId: 'a', name: 'Example.Show.1x01.mkv', category: 'sonarr', manual: false, client: 'Sonarr', bot: 'EX|Serie|02', network: 'irc.example.org', duration: 400, status: 'completed', size: 1073741824, added: '2026-12-19T12:00:00Z', completed: now.toISOString(), storage: '/downloads/sonarr/Example.Show.1x01.mkv' },
    { id: 2, nzoId: 'b', name: 'Example.2026.mkv', category: 'radarr', manual: false, client: null, status: 'failed', size: 0, completed: '2026-12-19T19:00:00Z', failMessage: 'The bot only offers passive DCC transfers' },
    { id: 1, nzoId: null, name: 'Example.Manual.mkv', category: null, manual: true, client: null, bot: 'EX|Film|03', network: 'irc.example.org', status: 'failed', size: 0, completed: '2026-12-19T18:00:00Z', failMessage: 'The free disk space ran out' },
  ];
  const history = (method: string, path: string) =>
    method === 'GET' && path.startsWith('/history?') ? { page: 1, pageSize: 20, totalRecords: 3, records: jobs } : undefined;

  it('shows finished jobs, newest first', async () => {
    const fetchMock = mockApi(history);
    renderAt('/activity/history');
    expect(await screen.findByText('Example.Show.1x01.mkv')).toBeTruthy();
    expect(screen.getByText('sonarr')).toBeTruthy();
    expect(screen.getByText('1 GiB')).toBeTruthy();
    expect(screen.getByTitle('Download completed')).toBeTruthy();
    expect(screen.getAllByTitle('Download failed')).toHaveLength(2);
    expect(screen.getByText('EX|Serie|02')).toBeTruthy();
    expect(screen.getByText('00:06:40')).toBeTruthy();
    expect(screen.getByText('Manual')).toBeTruthy();
    // the reason is in the details now
    expect(screen.queryByText('The bot only offers passive DCC transfers')).toBeNull();
    const [url] = requests(fetchMock, '/history');
    expect(Object.fromEntries(url.searchParams)).toEqual({ page: '1', pageSize: '20', sortKey: 'completed', sortDirection: 'descending' });
    // finished today: the time only, the whole date in the tooltip
    expect(screen.getByText('Date')).toBeTruthy();
    const time = `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`;
    expect(screen.getByText(time).getAttribute('title')).toContain(String(now.getFullYear()));
  });

  it('shows the details of a job', async () => {
    mockApi(history);
    renderAt('/activity/history');
    fireEvent.click(await screen.findByLabelText('Details for Example.2026.mkv'));
    let dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Download Failed')).toBeTruthy();
    expect(within(dialog).getByText('Grab ID').nextSibling?.textContent).toBe('b');
    expect(within(dialog).getByText('Message').nextSibling?.textContent).toBe('The bot only offers passive DCC transfers');
    expect(within(dialog).queryByText('Source')).toBeNull();
    fireEvent.click(within(dialog).getByText('Close'));
    expect(screen.queryByRole('dialog')).toBeNull();

    fireEvent.click(screen.getByLabelText('Details for Example.Show.1x01.mkv'));
    dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Download Completed')).toBeTruthy();
    const value = (title: string) => within(dialog).getByText(title).nextSibling?.textContent;
    expect(value('Name')).toBe('Example.Show.1x01.mkv');
    expect(value('Category')).toBe('sonarr');
    expect(value('Client')).toBe('Sonarr');
    expect(value('Bot')).toBe('EX|Serie|02');
    expect(value('Network')).toBe('irc.example.org');
    expect(value('Duration')).toBe('00:06:40');
    expect(value('Size')).toBe('1 GiB');
    expect(value('Added')).toMatch(/^Dec 19 2026 \d\d:\d\d:\d\d$/);
    expect(value('Source')).toBe('/downloads/sonarr/Example.Show.1x01.mkv');
    expect(within(dialog).queryByText('Grab ID')).toBeNull();
  });

  it('asks XG for the filter and the sort', async () => {
    const fetchMock = mockApi(history);
    renderAt('/activity/history');
    await screen.findByText('Example.2026.mkv');
    const last = () => Object.fromEntries(requests(fetchMock, '/history').at(-1)!.searchParams);

    fireEvent.click(screen.getByText('Filter'));
    fireEvent.click(await screen.findByRole('menuitemradio', { name: 'Failed' }));
    await vi.waitFor(() => expect(last()).toMatchObject({ page: '1', filter: 'failed' }));

    // a new key keeps the direction, the same key turns it
    fireEvent.click(screen.getByText('Name'));
    await vi.waitFor(() => expect(last()).toMatchObject({ sortKey: 'name', sortDirection: 'descending', filter: 'failed' }));
    fireEvent.click(screen.getByText('Name'));
    await vi.waitFor(() => expect(last()).toMatchObject({ sortKey: 'name', sortDirection: 'ascending' }));

    fireEvent.click(screen.getByText('Filter'));
    fireEvent.click(await screen.findByRole('menuitemradio', { name: 'All' }));
    await vi.waitFor(() => expect(last().filter).toBeUndefined());
  });

  it('comes back to the page it showed', async () => {
    const fetchMock = mockApi((method, path) =>
      method === 'GET' && path.startsWith('/history?') ? { page: 1, pageSize: 20, totalRecords: 45, records: jobs } : undefined
    );
    const first = renderAt('/activity/history');
    await screen.findByText('Example.2026.mkv');
    fireEvent.click(screen.getByLabelText('Go to next page'));
    await vi.waitFor(() => expect(requests(fetchMock, '/history').at(-1)?.searchParams.get('page')).toBe('2'));
    first.unmount();

    // as after Back: the same page again
    renderAt('/activity/history');
    await screen.findByText('Example.2026.mkv');
    expect(requests(fetchMock, '/history').at(-1)?.searchParams.get('page')).toBe('2');
  });

  it('clears the history after a question', async () => {
    let cleared = false;
    const fetchMock = mockApi((method, path) => {
      if (method === 'DELETE' && path === '/history') {
        cleared = true;
        return {};
      }
      return cleared && path.startsWith('/history?') ? { page: 1, pageSize: 20, totalRecords: 0, records: [] } : history(method, path);
    });
    const deletes = () => fetchMock.mock.calls.filter(([, init]) => init?.method === 'DELETE').length;
    renderAt('/activity/history');
    await screen.findByText('Example.Manual.mkv');
    fireEvent.click(screen.getByTitle('Clear'));
    const dialog = await screen.findByRole('dialog');
    expect(deletes()).toBe(0);
    fireEvent.click(within(dialog).getByText('Clear'));
    expect(await screen.findByText('No history found')).toBeTruthy();
    expect(deletes()).toBe(1);
  });

  it('reads the history again on Refresh', async () => {
    const fetchMock = mockApi((method, path) =>
      method === 'GET' && path.startsWith('/history?') ? { page: 1, pageSize: 50, totalRecords: 0, records: [] } : undefined
    );
    const reads = () => fetchMock.mock.calls.filter(([url]) => String(url).startsWith('/api/v1/history')).length;
    renderAt('/activity/history');
    expect(await screen.findByText('No history found')).toBeTruthy();
    const before = reads();
    fireEvent.click(screen.getByTitle('Refresh'));
    await vi.waitFor(() => expect(reads()).toBe(before + 1));
  });
});

describe('EventsPage', () => {
  it('words the event types and names what they are about', async () => {
    mockApi((method, path) =>
      method === 'GET' && path.startsWith('/notifications?')
        ? {
            page: 1, pageSize: 50, totalRecords: 4, records: [
              { guid: 'n1', type: 'channelBanned', level: 'error', time: '2026-12-19T20:00:00Z', objectName1: '#example', parentName1: 'irc.example.org' },
              { guid: 'n2', type: 'packetCompleted', level: 'info', time: '2026-12-19T19:00:00Z', objectName1: 'Example.2026.mkv', parentName1: 'EX|Film|01' },
              { guid: 'n3', type: 'somethingNew', level: 'debug', time: null },
              { guid: 'n4', type: 'packetIncomplete', level: 'warning', time: '2026-12-19T18:00:00Z', objectName1: 'Example.2025.mkv', parentName1: 'EX|Film|01' },
            ],
          }
        : undefined
    );
    renderAt('/system/events');
    expect(await screen.findByText('Banned from the channel')).toBeTruthy();
    expect(screen.getByText('#example (irc.example.org)')).toBeTruthy();
    expect(screen.getByText('Packet is complete')).toBeTruthy();
    expect(screen.getByText('Example.2026.mkv (EX|Film|01)')).toBeTruthy();
    expect(screen.getByText('Something new')).toBeTruthy();
    // the time right after the level icon, as Sonarr's events
    const cells = screen.getByText('Packet is complete').closest('tr')?.querySelectorAll('td');
    expect(cells?.[1].getAttribute('title')).toMatch(/2026 \d\d:\d\d$/);
    // Sonarr's level icons, the level in the tooltip
    const level = (text: string) => screen.getByText(text).closest('tr')?.querySelector('td [title]');
    expect(level('Banned from the channel')?.getAttribute('title')).toBe('error');
    expect(level('Banned from the channel')?.querySelector('svg')?.getAttribute('class')).toContain('lucide-bug');
    expect(level('Packet is not complete')?.getAttribute('title')).toBe('warning');
    expect(level('Packet is complete')?.getAttribute('title')).toBe('info');
    expect(level('Something new')?.getAttribute('title')).toBe('debug');
  });

  it('opens the details of an event on a click: its message, and its reason when it has one', async () => {
    mockApi((method, path) =>
      method === 'GET' && path.startsWith('/notifications?')
        ? {
            page: 1, pageSize: 50, totalRecords: 2, records: [
              {
                guid: 'n1', type: 'botConnectFailed', level: 'error', time: '2026-12-19T20:00:00Z',
                objectName1: 'Example.2026.mkv', parentName1: 'EX|Film|01',
                reason: 'attempt 3 of 3 failed (Connection refused 203.0.113.9:4000), disabling packet',
              },
              { guid: 'n2', type: 'channelJoined', level: 'info', time: '2026-12-19T19:00:00Z', objectName1: '#example', parentName1: 'irc.example.org', reason: null },
            ],
          }
        : undefined
    );
    renderAt('/system/events');
    fireEvent.click(await screen.findByText('Packet could not be downloaded'));
    let dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Details')).toBeTruthy();
    // Sonarr's blocks: the message, then the reason where Sonarr has the exception
    expect(within(dialog).getByText('Message')).toBeTruthy();
    expect(within(dialog).getByText('Packet could not be downloaded: Example.2026.mkv (EX|Film|01)')).toBeTruthy();
    expect(within(dialog).getByText('Reason')).toBeTruthy();
    expect(
      within(dialog).getByText('attempt 3 of 3 failed (Connection refused 203.0.113.9:4000), disabling packet')
    ).toBeTruthy();
    // the button of the footer, not the cross of the header
    fireEvent.click(within(dialog).getByText('Close'));
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    fireEvent.click(screen.getByText('Channel joined'));
    dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Channel joined: #example (irc.example.org)')).toBeTruthy();
    expect(within(dialog).queryByText('Reason')).toBeNull();
  });

  it('says so when nothing happened, and reads again on Refresh', async () => {
    const fetchMock = mockApi((method, path) =>
      method === 'GET' && path.startsWith('/notifications?') ? { page: 1, pageSize: 50, totalRecords: 0, records: [] } : undefined
    );
    const reads = () => fetchMock.mock.calls.filter(([url]) => String(url).startsWith('/api/v1/notifications')).length;
    renderAt('/system/events');
    expect(await screen.findByText('No events found')).toBeTruthy();
    const before = reads();
    fireEvent.click(screen.getByTitle('Refresh'));
    await vi.waitFor(() => expect(reads()).toBe(before + 1));
  });

  const events = (method: string, path: string) =>
    method === 'GET' && path.startsWith('/notifications?')
      ? { page: 1, pageSize: 50, totalRecords: 1, records: [{ guid: 'n1', type: 'channelBanned', level: 'error', time: '2026-12-19T20:00:00Z', objectName1: '#example' }] }
      : method === 'DELETE' && path === '/notifications' ? {} : undefined;

  it('clears the events only after the modal confirms it', async () => {
    const fetchMock = mockApi(events);
    renderAt('/system/events');
    await screen.findByText('Banned from the channel');

    fireEvent.click(screen.getByTitle('Clear'));
    let dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Clear Events')).toBeTruthy();
    expect(within(dialog).getByText('Are you sure you want to clear all events?')).toBeTruthy();
    fireEvent.click(within(dialog).getByText('Cancel'));
    expect(requests(fetchMock, '/notifications', 'DELETE')).toHaveLength(0);

    const reads = requests(fetchMock, '/notifications').length;
    fireEvent.click(screen.getByTitle('Clear'));
    dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Clear' }));
    await vi.waitFor(() => expect(requests(fetchMock, '/notifications', 'DELETE')).toHaveLength(1));
    // and reads them again
    await vi.waitFor(() => expect(requests(fetchMock, '/notifications').length).toBeGreaterThan(reads));
  });

  it('asks XG for a level and the order', async () => {
    const fetchMock = mockApi(events);
    renderAt('/system/events');
    await screen.findByText('Banned from the channel');
    const last = () => Object.fromEntries(requests(fetchMock, '/notifications').at(-1)!.searchParams);
    expect(last()).toEqual({ page: '1', pageSize: '50', sortDirection: 'descending' });

    fireEvent.click(screen.getByText('Filter'));
    const menu = await screen.findByRole('menu');
    expect(within(menu).getAllByRole('menuitemradio').map((item) => item.textContent)).toEqual(['All', 'Info', 'Warning', 'Error']);
    fireEvent.click(within(menu).getByRole('menuitemradio', { name: 'Error' }));
    await vi.waitFor(() => expect(last()).toMatchObject({ level: 'error' }));

    fireEvent.click(screen.getByText('Time'));
    await vi.waitFor(() => expect(last()).toMatchObject({ level: 'error', sortDirection: 'ascending' }));

    // the page size only: the columns stay
    fireEvent.click(screen.getByTitle('Options'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByLabelText('Page Size')).toBeTruthy();
    expect(within(dialog).queryByText('Columns')).toBeNull();
  });
});

const config = {
  autoRegisterNickserv: false,
  fileHandlers: [{ regex: '\\.rar$', process: { command: '/usr/bin/unrar', arguments: 'x %FILE%', next: null } }],
  ircNick: 'xg-example', ircPasswordSet: true, ircRegisterEmail: '',
  maxDownloadSpeedInKB: 0, readyPath: '/downloads/', tempPath: '/config/temp/',
  useWebserver: true, webserverPort: 5556, maxDownloads: 3,
  bindAddress: '*', urlBase: '', instanceName: 'XDCCGetarr', applicationUrl: '', logLevel: 'info', logSizeLimit: 1,
  authenticationMethod: 'forms', authenticationRequired: 'enabled', certificateValidation: 'enabled',
  username: 'xdccgetarr',
  trustedNetworks: ['172.18.0.0/16'],
  allowedHosts: [] as string[], fromEnvironment: [] as string[],
  clientAddress: '203.0.113.5', proxyAddress: '127.0.0.1',
};

const configApi = (method: string, path: string, body?: unknown) => {
  if (path === '/config' && method === 'GET') return config;
  if (path === '/config' && method === 'PUT') return { ...config, ...(body as object) };
  if (path === '/files') return [];
  return undefined;
};

const bodies = (fetchMock: ReturnType<typeof mockApi>, route: string, method: string) =>
  fetchMock.mock.calls
    .filter(([url, init]) => url === `/api/v1${route}` && init?.method === method)
    .map(([, init]) => JSON.parse(String(init?.body)));

describe('GeneralSettingsPage', () => {
  const save = () => (screen.queryByTitle('Save Changes') ?? screen.getByTitle('No Changes')) as HTMLButtonElement;

  it('shows the settings and sends only what changed', async () => {
    const fetchMock = mockApi(configApi);
    renderAt('/settings/general');
    const nick = (await screen.findByLabelText('Nick')) as HTMLInputElement;
    expect(nick.value).toBe('xg-example');
    expect(screen.getByText('Set; leave it empty to keep it')).toBeTruthy();
    expect((screen.getByLabelText('NickServ Password') as HTMLInputElement).value).toBe('');
    expect(screen.getByText('/usr/bin/unrar x %FILE%')).toBeTruthy();
    expect(screen.queryByLabelText('Use Elasticsearch')).toBeNull();
    // the port is read at start only; the folders are in Settings › Downloads
    expect(screen.getAllByText('Requires restart to take effect')).toHaveLength(1);
    expect(screen.queryByLabelText('Download Folder')).toBeNull();
    expect(save().textContent).toBe('No Changes');
    expect(save().disabled).toBe(true);

    fireEvent.change(screen.getByLabelText('Maximum Downloads'), { target: { value: '5' } });
    expect(save().textContent).toBe('Save Changes');
    fireEvent.change(nick, { target: { value: 'xg example' } });
    // the error under the input, and nothing is sent while it is there
    const error = screen.getByText('Required, without spaces');
    expect(nick.compareDocumentPosition(error) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(save().disabled).toBe(true);

    fireEvent.change(nick, { target: { value: 'xg-example' } });
    fireEvent.click(save());
    await vi.waitFor(() => expect(bodies(fetchMock, '/config', 'PUT')).toEqual([{ maxDownloads: 5 }]));
    // saved: nothing pending, and no message about it
    await vi.waitFor(() => expect(save().textContent).toBe('No Changes'));
    expect(screen.queryByText('Saved.')).toBeNull();
  });

  it('shows the advanced settings only when asked', async () => {
    mockApi(configApi);
    renderAt('/settings/general');
    await screen.findByLabelText('Nick');
    expect(screen.queryByLabelText('Bind Address')).toBeNull();
    expect(screen.queryByLabelText('URL Base')).toBeNull();
    // as Sonarr's: the port is no advanced setting
    expect((screen.getByLabelText('Port Number') as HTMLInputElement).value).toBe('5556');
    // not advanced, unlike Sonarr's
    expect(screen.getByLabelText('Retention')).toBeTruthy();

    fireEvent.click(screen.getByTitle('Hidden, click to show'));
    expect(screen.queryByLabelText('Temporary Folder')).toBeNull();
    expect((screen.getByLabelText('Bind Address') as HTMLInputElement).value).toBe('*');
    expect(screen.getByLabelText('NickServ Email')).toBeTruthy();
    // every setting of Host
    expect(screen.getAllByText('Requires restart to take effect')).toHaveLength(4);
    expect(screen.getByText('Hide Advanced')).toBeTruthy();
    // and the choice is kept for the next visit
    expect(window.localStorage.getItem('xdccgetarr_advanced_settings')).toContain('"showAdvancedSettings":true');

    // a row with an error stays when they are hidden again: it keeps Save disabled
    fireEvent.change(screen.getByLabelText('Port Number'), { target: { value: '70000' } });
    fireEvent.click(screen.getByTitle('Shown, click to hide'));
    expect(screen.getByText('A whole number from 1 to 65535')).toBeTruthy();
    expect(screen.queryByLabelText('Temporary Folder')).toBeNull();
  });

  it('saves with Ctrl+S, in a field too', async () => {
    const fetchMock = mockApi(configApi);
    renderAt('/settings/general');
    const folder = await screen.findByLabelText('Nick');
    // nothing to save: the browser's own Ctrl+S is still kept from the page
    expect(fireEvent.keyDown(folder, { key: 's', which: 83, ctrlKey: true })).toBe(false);
    expect(bodies(fetchMock, '/config', 'PUT')).toHaveLength(0);

    fireEvent.change(folder, { target: { value: 'xg-other' } });
    // mousetrap's mod: Ctrl, Cmd on a Mac
    fireEvent.keyDown(folder, { key: 's', which: 83, ctrlKey: true });
    await vi.waitFor(() => expect(bodies(fetchMock, '/config', 'PUT')).toEqual([{ ircNick: 'xg-other' }]));
  });

  it('asks before leaving unsaved changes', async () => {
    mockApi(configApi);
    renderAt('/settings/general');
    fireEvent.change(await screen.findByLabelText('Nick'), { target: { value: 'xg-other' } });
    // the browser asks before a reload or closing the tab
    const unload = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(unload);
    expect(unload.defaultPrevented).toBe(true);

    fireEvent.click(screen.getByText('Queue'));
    let dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Unsaved Changes')).toBeTruthy();
    expect(within(dialog).getByText('You have unsaved changes, are you sure you want to leave this page?')).toBeTruthy();
    fireEvent.click(within(dialog).getByText('Stay and review changes'));
    expect(screen.queryByRole('dialog')).toBeNull();
    expect((screen.getByLabelText('Nick') as HTMLInputElement).value).toBe('xg-other');

    fireEvent.click(screen.getByText('Queue'));
    dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByText('Discard changes and leave'));
    expect(await screen.findByText('Queue is empty')).toBeTruthy();
  });

  it('leaves once a save running when the user clicked away is done', async () => {
    const fetchMock = mockApi(configApi);
    const answer = fetchMock.getMockImplementation()!;
    let release = () => {};
    fetchMock.mockImplementation(async (url: string, init?: RequestInit) => {
      if (init?.method === 'PUT') await new Promise<void>((resolve) => (release = resolve));
      return answer(url, init);
    });
    renderAt('/settings/general');
    fireEvent.change(await screen.findByLabelText('Nick'), { target: { value: 'xg-other' } });
    fireEvent.click(screen.getByTitle('Save Changes'));
    fireEvent.click(screen.getByText('Queue'));
    expect(await screen.findByRole('dialog')).toBeTruthy();

    // typing during the save keeps it attached to the page
    fireEvent.change(screen.getByLabelText('Nick'), { target: { value: 'xg-other' } });
    await act(async () => release());
    expect(await screen.findByText('Queue is empty')).toBeTruthy();
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('shows a failed save at the top', async () => {
    mockApi((method, path, body) => (method === 'PUT' ? undefined : configApi(method, path, body)));
    renderAt('/settings/general');
    fireEvent.change(await screen.findByLabelText('Nick'), { target: { value: 'xg-other' } });
    fireEvent.click(screen.getByTitle('Save Changes'));
    expect(await screen.findByText('Unable to save General settings: not found')).toBeTruthy();
    // the change is still there to try again
    expect(save().textContent).toBe('Save Changes');
  });

  it('changes the password in its modal, with the current one, and stays logged in', async () => {
    const fetchMock = mockApi((method, path, body) => {
      if (method === 'PUT' && path === '/password') {
        return (body as { currentPassword: string }).currentPassword === 'xgisgreat'
          ? new Response(null, { status: 204 })
          : new Response(JSON.stringify({ message: 'The current password is wrong' }), { status: 400 });
      }
      return configApi(method, path, body);
    });
    renderAt('/settings/general');
    // not an advanced setting
    fireEvent.click(await screen.findByRole('button', { name: 'Change Password' }));
    const dialog = await screen.findByRole('dialog');
    const saveButton = within(dialog).getByRole('button', { name: 'Save' }) as HTMLButtonElement;
    expect(saveButton.disabled).toBe(true);
    fireEvent.change(within(dialog).getByLabelText('Current Password'), { target: { value: 'wrong' } });
    fireEvent.change(within(dialog).getByLabelText('New Password'), { target: { value: 'new one' } });
    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'new two' } });
    expect(within(dialog).getByText('Must match the new password')).toBeTruthy();
    expect(saveButton.disabled).toBe(true);

    fireEvent.change(within(dialog).getByLabelText('Password Confirmation'), { target: { value: 'new one' } });
    fireEvent.click(saveButton);
    // XG's 400 in the modal; a 401 would have meant the login page
    expect(await within(dialog).findByText('The current password is wrong')).toBeTruthy();
    expect(screen.getByLabelText('Nick')).toBeTruthy();

    fireEvent.change(within(dialog).getByLabelText('Current Password'), { target: { value: 'xgisgreat' } });
    fireEvent.click(saveButton);
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(bodies(fetchMock, '/password', 'PUT')).toEqual([
      { currentPassword: 'wrong', newPassword: 'new one' },
      { currentPassword: 'xgisgreat', newPassword: 'new one' },
    ]);
    // nothing for the page's Save Changes, and no password in the settings
    expect(save().textContent).toBe('No Changes');
    expect(bodies(fetchMock, '/config', 'PUT')).toHaveLength(0);
  });

  it('changes the username in its modal, with the current password', async () => {
    let username = 'xdccgetarr';
    const fetchMock = mockApi((method, path, body) => {
      if (method === 'PUT' && path === '/password') {
        const change = body as { currentPassword: string; username: string };
        if (change.username !== change.username.trim()) {
          return new Response(JSON.stringify({ message: 'username must not start or end with a space' }), { status: 400 });
        }
        if (change.currentPassword !== 'xgisgreat') {
          return new Response(JSON.stringify({ message: 'The current password is wrong' }), { status: 400 });
        }
        username = change.username;
        return new Response(null, { status: 204 });
      }
      return path === '/config' && method === 'GET' ? { ...config, username } : configApi(method, path, body);
    });
    renderAt('/settings/general');
    const shown = (await screen.findByLabelText('Username')) as HTMLInputElement;
    expect(shown.value).toBe('xdccgetarr');
    expect(shown.readOnly).toBe(true);

    fireEvent.click(screen.getByRole('button', { name: 'Change Username' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Change Username')).toBeTruthy();
    // no new password asked
    expect(within(dialog).queryByLabelText('New Password')).toBeNull();
    const saveButton = within(dialog).getByRole('button', { name: 'Save' }) as HTMLButtonElement;
    const field = within(dialog).getByLabelText('Username') as HTMLInputElement;
    expect(field.value).toBe('xdccgetarr');
    // nothing to save while it is the same, in any case
    fireEvent.change(within(dialog).getByLabelText('Current Password'), { target: { value: 'xgisgreat' } });
    expect(saveButton.disabled).toBe(true);
    fireEvent.change(field, { target: { value: 'XdccGetarr' } });
    expect(saveButton.disabled).toBe(true);
    fireEvent.change(field, { target: { value: 'me:you' } });
    fireEvent.change(within(dialog).getByLabelText('Current Password'), { target: { value: 'wrong' } });
    expect(within(dialog).getByText("Must not contain ':'")).toBeTruthy();
    expect(saveButton.disabled).toBe(true);

    // what XG refuses beyond the ':' is its answer, as it gives it; nothing is trimmed
    fireEvent.change(field, { target: { value: ' me' } });
    expect(saveButton.disabled).toBe(false);
    fireEvent.click(saveButton);
    expect(await within(dialog).findByText('username must not start or end with a space')).toBeTruthy();

    fireEvent.change(field, { target: { value: 'me' } });
    fireEvent.click(saveButton);
    expect(await within(dialog).findByText('The current password is wrong')).toBeTruthy();
    fireEvent.change(within(dialog).getByLabelText('Current Password'), { target: { value: 'xgisgreat' } });
    fireEvent.click(saveButton);
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(bodies(fetchMock, '/password', 'PUT')).toEqual([
      { currentPassword: 'wrong', username: ' me' },
      { currentPassword: 'wrong', username: 'me' },
      { currentPassword: 'xgisgreat', username: 'me' },
    ]);
    // shown as XG has it now, and not saved with the page
    await vi.waitFor(() => expect((screen.getByLabelText('Username') as HTMLInputElement).value).toBe('me'));
    expect(bodies(fetchMock, '/config', 'PUT')).toHaveLength(0);
  });

  it('shows the host and security settings, and the address XG sees', async () => {
    mockApi(configApi);
    renderAt('/settings/general');
    expect(await screen.findByText('Host')).toBeTruthy();
    expect(screen.getByText('Security')).toBeTruthy();
    const notice = screen.getByText(/XG sees this browser as/).closest('div') as HTMLElement;
    expect(notice.textContent).toContain('203.0.113.5 through the proxy 127.0.0.1');
    // as in Sonarr: Forms only, Basic and External from xg.config or the environment
    const method = screen.getByLabelText('Authentication') as HTMLSelectElement;
    expect(method.value).toBe('forms');
    expect(Array.from(method.options).map((option) => option.textContent)).toEqual(['Forms (Login Page)']);
    const required = screen.getByLabelText('Authentication Required') as HTMLSelectElement;
    expect(required.value).toBe('enabled');
    expect(Array.from(required.options).map((option) => option.textContent)).toEqual([
      'Enabled',
      'Disabled for Local Addresses',
      'Disabled for Localhost',
    ]);
    expect((screen.getByLabelText('Trusted Networks') as HTMLInputElement).value).toBe('172.18.0.0/16');
    expect(screen.getByText(/that trusted reverse proxies are on/)).toBeTruthy();
    expect(screen.queryByLabelText('Allowed Networks')).toBeNull();
    expect(screen.queryByLabelText('Trusted Host Names')).toBeNull();
  });

  it('shows Basic and External while xg.config sets them, without offering them', async () => {
    for (const [value, label] of [['basic', 'Basic (Browser Popup)'], ['external', 'External']]) {
      mockApi((method, path, body) =>
        path === '/config' && method === 'GET' ? { ...config, authenticationMethod: value } : configApi(method, path, body)
      );
      const { unmount } = renderAt('/settings/general');
      const select = (await screen.findByLabelText('Authentication')) as HTMLSelectElement;
      expect(select.value).toBe(value);
      const options = Array.from(select.options);
      expect(options.map((option) => option.textContent)).toEqual(['Forms (Login Page)', label]);
      expect(options[1].disabled).toBe(true);
      if (value === 'external') {
        // no login of XG to require, and a warning
        expect(screen.queryByLabelText('Authentication Required')).toBeNull();
        expect(screen.getByText(/XG asks for no password at all/)).toBeTruthy();
      }
      unmount();
    }
  });

  it('shows a network that is none under its list and saves nothing', async () => {
    const fetchMock = mockApi(configApi);
    renderAt('/settings/general');
    const trusted = await screen.findByLabelText('Trusted Networks');
    fireEvent.change(trusted, { target: { value: '172.18.0.0/16, 10.0.0/33' } });
    expect(screen.getByText('Not a network like 192.168.0.0/16 or fd00::/8: 10.0.0/33')).toBeTruthy();
    expect(save().disabled).toBe(true);
    fireEvent.keyDown(trusted, { key: 's', which: 83, ctrlKey: true });
    expect(bodies(fetchMock, '/config', 'PUT')).toHaveLength(0);

    // the same networks written differently are no change
    fireEvent.change(trusted, { target: { value: ' 172.18.0.0/16 ' } });
    expect(save().textContent).toBe('No Changes');
  });

  it('asks once, listing what XG says will change, before a security change that needs it', async () => {
    const warnings = [
      'The host this page was opened under (xg) is not in the new Allowed Hosts: XG will answer 400 to everything under it, this page included.',
      'Authentication is no longer required from local addresses: anyone in 10.0.0.0/8 uses XG without a password.',
    ];
    const fetchMock = mockApi((method, path, body) => {
      if (method === 'PUT' && path === '/config' && !(body as { confirm?: boolean }).confirm) {
        return new Response(JSON.stringify({ message: 'Confirm these changes with confirm: true', confirmationRequired: true, changes: warnings }), { status: 400 });
      }
      return configApi(method, path, body);
    });
    renderAt('/settings/general');
    fireEvent.change(await screen.findByLabelText('Allowed Hosts'), { target: { value: 'xg.example.com' } });
    fireEvent.change(screen.getByLabelText('Authentication Required'), { target: { value: 'disabledForLocalAddresses' } });
    fireEvent.click(save());

    let dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Confirm Security Changes')).toBeTruthy();
    expect(within(dialog).getAllByRole('listitem').map((item) => item.textContent)).toEqual(warnings);
    // the 400 is the question, not an error of the page
    expect(screen.queryByText(/Unable to save General settings/)).toBeNull();

    // Cancel: nothing more is sent, the changes stay to review
    fireEvent.click(within(dialog).getByText('Cancel'));
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(bodies(fetchMock, '/config', 'PUT')).toHaveLength(1);
    expect(save().textContent).toBe('Save Changes');

    fireEvent.click(save());
    dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByText('Save Anyway'));
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(bodies(fetchMock, '/config', 'PUT')).toEqual([
      { authenticationRequired: 'disabledForLocalAddresses', allowedHosts: ['xg.example.com'] },
      { authenticationRequired: 'disabledForLocalAddresses', allowedHosts: ['xg.example.com'] },
      { authenticationRequired: 'disabledForLocalAddresses', allowedHosts: ['xg.example.com'], confirm: true },
    ]);
    await vi.waitFor(() => expect(save().textContent).toBe('No Changes'));
  });

  it('offers Certificate Validation as Sonarr, warns when it is disabled, and confirms lowering it', async () => {
    const warning = 'Certificate Validation becomes Disabled: no certificate is checked.';
    const fetchMock = mockApi((method, path, body) => {
      if (method === 'PUT' && path === '/config' && !(body as { confirm?: boolean }).confirm) {
        return new Response(JSON.stringify({ message: 'Confirm these changes with confirm: true', confirmationRequired: true, changes: [warning] }), { status: 400 });
      }
      return configApi(method, path, body);
    });
    renderAt('/settings/general');
    const select = (await screen.findByLabelText('Certificate Validation')) as HTMLSelectElement;
    expect(select.value).toBe('enabled');
    expect(Array.from(select.options).map((option) => option.textContent)).toEqual(['Enabled', 'Disabled for Local Addresses', 'Disabled']);
    expect(screen.getByText(/for HTTPS and IRC over TLS/)).toBeTruthy();
    // between the password and the Trusted Networks, as in Sonarr's order
    const trusted = screen.getByLabelText('Trusted Networks');
    expect(select.compareDocumentPosition(trusted) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.queryByText(/No certificate is checked/)).toBeNull();

    fireEvent.change(select, { target: { value: 'disabled' } });
    expect(screen.getByText(/No certificate is checked/)).toBeTruthy();
    fireEvent.click(save());
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getAllByRole('listitem').map((item) => item.textContent)).toEqual([warning]);
    fireEvent.click(within(dialog).getByText('Save Anyway'));
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(bodies(fetchMock, '/config', 'PUT')).toEqual([
      { certificateValidation: 'disabled' },
      { certificateValidation: 'disabled', confirm: true },
    ]);
  });

  it('shows what the environment sets read-only and leaves it out of the save', async () => {
    const fetchMock = mockApi((method, path, body) =>
      path === '/config' && method === 'GET'
        ? {
            ...config,
            authenticationRequired: 'disabledForLocalAddresses',
            trustedNetworks: ['172.18.0.0/16'],
            allowedHosts: ['xg', 'localhost'],
            fromEnvironment: ['authenticationRequired', 'trustedNetworks', 'allowedHosts', 'username'],
          }
        : configApi(method, path, body)
    );
    renderAt('/settings/general');
    expect(await screen.findByText('Set by XG__AUTH__USERNAME in the environment')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Change Username' })).toBeNull();
    const required = (await screen.findByLabelText('Authentication Required')) as HTMLSelectElement;
    expect(required.value).toBe('disabledForLocalAddresses');
    expect(required.disabled).toBe(true);
    expect(screen.getByText('Set by XG__AUTH__REQUIRED in the environment')).toBeTruthy();
    const trusted = screen.getByLabelText('Trusted Networks') as HTMLInputElement;
    expect(trusted.value).toBe('172.18.0.0/16');
    expect(trusted.readOnly).toBe(true);
    expect(screen.getByText('Set by XG__SERVER__TRUSTEDNETWORKS in the environment')).toBeTruthy();
    const hosts = screen.getByLabelText('Allowed Hosts') as HTMLInputElement;
    expect(hosts.value).toBe('xg, localhost');
    expect(hosts.readOnly).toBe(true);
    expect(screen.getByText('Set by XG__SERVER__ALLOWEDHOSTS in the environment')).toBeTruthy();
    // what xg.config sets stays editable
    expect((screen.getByLabelText('Authentication') as HTMLSelectElement).disabled).toBe(false);
    expect(screen.queryByText(/XG__AUTH__METHOD/)).toBeNull();

    fireEvent.change(screen.getByLabelText('Maximum Downloads'), { target: { value: '4' } });
    fireEvent.click(save());
    await vi.waitFor(() => expect(bodies(fetchMock, '/config', 'PUT')).toEqual([{ maxDownloads: 4 }]));
  });

  it('checks and saves the Allowed Hosts', async () => {
    const fetchMock = mockApi(configApi);
    renderAt('/settings/general');
    const hosts = (await screen.findByLabelText('Allowed Hosts')) as HTMLInputElement;
    expect(hosts.value).toBe('');
    expect(hosts.readOnly).toBe(false);
    expect(screen.getByText(/Leave empty to allow all hosts/)).toBeTruthy();
    fireEvent.change(hosts, { target: { value: 'xg, xg.example.com:8080' } });
    expect(screen.getByText('Not a host name like xg or xg.example.com, *.example.com, an IP address or *: xg.example.com:8080')).toBeTruthy();
    expect(save().disabled).toBe(true);
    fireEvent.change(hosts, { target: { value: 'xg, XG.Example.Com., localhost, [::1], *.example.org' } });
    fireEvent.click(save());
    await vi.waitFor(() =>
      expect(bodies(fetchMock, '/config', 'PUT')).toEqual([{ allowedHosts: ['xg', 'xg.example.com', 'localhost', '::1', '*.example.org'] }])
    );
  });

  it('saves the host settings for the next start', async () => {
    const fetchMock = mockApi(configApi);
    renderAt('/settings/general');
    await screen.findByLabelText('Nick');
    fireEvent.click(screen.getByTitle('Hidden, click to show'));
    fireEvent.change(screen.getByLabelText('URL Base'), { target: { value: '/xg' } });
    fireEvent.change(screen.getByLabelText('Instance Name'), { target: { value: 'Den' } });
    fireEvent.change(screen.getByLabelText('Bind Address'), { target: { value: '192.168.1.5' } });
    fireEvent.click(save());
    await vi.waitFor(() =>
      expect(bodies(fetchMock, '/config', 'PUT')).toEqual([{ bindAddress: '192.168.1.5', urlBase: '/xg', instanceName: 'Den' }])
    );
  });

  it('shows the Application URL with the advanced settings and saves it, in effect at once', async () => {
    const fetchMock = mockApi(configApi);
    renderAt('/settings/general');
    await screen.findByLabelText('Nick');
    expect(screen.queryByLabelText('Application URL')).toBeNull();
    fireEvent.click(screen.getByTitle('Hidden, click to show'));
    const url = screen.getByLabelText('Application URL') as HTMLInputElement;
    expect(url.value).toBe('');
    expect(screen.getByText("This application's external URL including http(s)://, port and URL base")).toBeTruthy();
    // no restart: Connect reads it when it sends
    const row = url.closest('.row') as HTMLElement;
    expect(within(row).getByText('Application URL')).toBeTruthy();
    expect(within(row).queryByText('Requires restart to take effect')).toBeNull();
    fireEvent.change(url, { target: { value: 'https://xg.example.com/xg' } });
    fireEvent.click(save());
    await vi.waitFor(() =>
      expect(bodies(fetchMock, '/config', 'PUT')).toEqual([{ applicationUrl: 'https://xg.example.com/xg' }])
    );
  });

  it('saves the log level, in effect at once, and warns about Trace', async () => {
    const fetchMock = mockApi(configApi);
    renderAt('/settings/general');
    await screen.findByLabelText('Nick');
    fireEvent.change(screen.getByLabelText('Log Level'), { target: { value: 'trace' } });
    expect(screen.getByText('Trace logging should only be enabled temporarily')).toBeTruthy();
    fireEvent.click(save());
    await vi.waitFor(() => expect(bodies(fetchMock, '/config', 'PUT')).toEqual([{ logLevel: 'trace' }]));
  });

  it('shows the log level of XG__LOG__LEVEL read-only', async () => {
    mockApi((method, path) =>
      method === 'GET' && path === '/config'
        ? { ...config, logLevel: 'debug', fromEnvironment: ['logLevel'] }
        : configApi(method, path)
    );
    renderAt('/settings/general');
    await screen.findByLabelText('Nick');
    expect((screen.getByLabelText('Log Level') as HTMLSelectElement).disabled).toBe(true);
    expect(screen.getByText('Set by XG__LOG__LEVEL in the environment')).toBeTruthy();
  });

  it('adds, edits and deletes file handlers, saved at once', async () => {
    const fetchMock = mockApi((method, path, body) =>
      method === 'PUT' && path === '/config/filehandlers' ? { ...config, ...(body as object) } : configApi(method, path, body)
    );
    renderAt('/settings/general');
    const card = await screen.findByLabelText('Edit File Handler, \\.rar$');
    expect(within(card.parentElement as HTMLElement).getByText('1 command')).toBeTruthy();

    // a new one: required fields first
    fireEvent.click(screen.getByLabelText('Add File Handler'));
    let dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Add File Handler')).toBeTruthy();
    expect(within(dialog).getByText(/never hand it to a shell/)).toBeTruthy();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(within(dialog).getByText('Required')).toBeTruthy();
    expect(bodies(fetchMock, '/config/filehandlers', 'PUT')).toHaveLength(0);

    fireEvent.change(within(dialog).getByLabelText('Full Path Regex'), { target: { value: '\\.mkv$' } });
    fireEvent.change(within(dialog).getByLabelText('Command 1'), { target: { value: ' /bin/echo ' } });
    fireEvent.change(within(dialog).getByLabelText('Arguments 1'), { target: { value: '%PATH%' } });
    fireEvent.click(within(dialog).getByLabelText('Add a command'));
    fireEvent.change(within(dialog).getByLabelText('Command 2'), { target: { value: '/bin/touch' } });
    fireEvent.change(within(dialog).getByLabelText('Arguments 2'), { target: { value: '%FOLDER%done' } });
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'xgisgreat' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(bodies(fetchMock, '/config/filehandlers', 'PUT')).toEqual([
      {
        fileHandlers: [
          config.fileHandlers[0],
          {
            regex: '\\.mkv$',
            process: { command: '/bin/echo', arguments: '%PATH%', next: { command: '/bin/touch', arguments: '%FOLDER%done', next: null } },
          },
        ],
        password: 'xgisgreat',
      },
    ]);
    // the card of the new one, from XG's answer
    expect(within((await screen.findByLabelText('Edit File Handler, \\.mkv$')).parentElement as HTMLElement).getByText('2 commands')).toBeTruthy();

    // one changed, the rest kept
    fireEvent.click(screen.getByLabelText('Edit File Handler, \\.mkv$'));
    dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByLabelText('Remove command 1'));
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'xgisgreat' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await vi.waitFor(() => expect(bodies(fetchMock, '/config/filehandlers', 'PUT')).toHaveLength(2));
    expect(bodies(fetchMock, '/config/filehandlers', 'PUT')[1].fileHandlers[1]).toEqual({
      regex: '\\.mkv$',
      process: { command: '/bin/touch', arguments: '%FOLDER%done', next: null },
    });
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    // deleted after the warning
    fireEvent.click(screen.getByLabelText('Edit File Handler, \\.rar$'));
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Delete' }));
    dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Delete File Handler')).toBeTruthy();
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'xgisgreat' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await vi.waitFor(() => expect(bodies(fetchMock, '/config/filehandlers', 'PUT')).toHaveLength(3));
    expect(bodies(fetchMock, '/config/filehandlers', 'PUT')[2].fileHandlers.map((h: { regex: string }) => h.regex)).toEqual(['\\.mkv$']);
    expect(bodies(fetchMock, '/config/filehandlers', 'PUT')[2].password).toBe('xgisgreat');
    // none of it for the page's Save Changes
    expect(save().textContent).toBe('No Changes');
  });


  it('asks the web password for a file handler, and a wrong one keeps the browser logged in', async () => {
    mockApi((method, path, body) =>
      method === 'PUT' && path === '/config/filehandlers'
        ? new Response(JSON.stringify({ message: 'The password is wrong', passwordRequired: true }), { status: 401 })
        : configApi(method, path, body)
    );
    renderAt('/settings/general');
    fireEvent.click(await screen.findByLabelText('Edit File Handler, \\.rar$'));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Password'), { target: { value: 'guess' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(await within(dialog).findByText(/The password is wrong/)).toBeTruthy();
    // still on the settings page, not the login
    expect(screen.getByLabelText('Nick')).toBeTruthy();
  });
  it('says so when the settings do not load', async () => {
    mockApi(() => undefined);
    renderAt('/settings/general');
    expect(await screen.findByText('Unable to load General settings')).toBeTruthy();
  });
});

describe('Settings', () => {
  it('links to every settings page', async () => {
    mockApi(() => undefined);
    renderAt('/settings');
    const main = await screen.findByRole('main');
    expect(within(main).getByText('General').closest('a')?.getAttribute('href')).toBe('/settings/general');
    expect(within(main).getByText('API Keys').closest('a')?.getAttribute('href')).toBe('/settings/apikeys');
  });
});

describe('ApiKeysPage', () => {
  const apiKeys = [
    { id: 'k1', name: 'Prowlarr', key: '3f2b8c1e-5d4a-4c7b-9e1f-0a6d2b7c8e91', enabled: true, successCount: 12, errorCount: 1 },
    { id: 'k2', name: 'Sonarr', key: 'c4e7a1b2-9d8f-4e6c-a5b3-f1e2d3c4b5a6', enabled: false, successCount: 0, errorCount: 0 },
  ];
  // no request names a key in its URL: proxies log URLs
  const noKeyInUrls = (fetchMock: ReturnType<typeof mockApi>) =>
    expect(fetchMock.mock.calls.some(([url]) => apiKeys.some((k) => String(url).includes(k.key)))).toBe(false);

  it('shows a card per key, without the key', async () => {
    mockApi((method, path) => (path === '/apikeys' && method === 'GET' ? apiKeys : undefined));
    renderAt('/settings/apikeys');
    const card = (await screen.findByLabelText('Edit API Key, Prowlarr')).parentElement as HTMLElement;
    expect([...card.querySelectorAll('span')].map((span) => span.textContent)).toEqual(
      expect.arrayContaining(['Enabled', '12 successes', '1 error'])
    );
    expect(within(screen.getByLabelText('Edit API Key, Sonarr').parentElement as HTMLElement).getByText('Disabled')).toBeTruthy();
    expect(screen.queryByText(apiKeys[0].key)).toBeNull();
    expect(screen.getByLabelText('Add API Key')).toBeTruthy();
  });

  it('opens a key, copies it and enables it', async () => {
    const writeText = vi.fn(async () => undefined);
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true });

    try {
      const fetchMock = mockApi((method, path, body) => {
        if (path === '/apikeys' && method === 'GET') return apiKeys;
        if (path === '/apikeys/k2' && method === 'PUT') return { ...apiKeys[1], ...(body as object) };
        return undefined;
      });
      renderAt('/settings/apikeys');
      fireEvent.click(await screen.findByLabelText('Edit API Key, Sonarr'));
      const dialog = await screen.findByRole('dialog');
      expect(within(dialog).getByText('Edit API Key')).toBeTruthy();
      const key = within(dialog).getByLabelText('API Key') as HTMLInputElement;
      expect(key.value).toBe(apiKeys[1].key);
      expect(key.readOnly).toBe(true);
      expect((within(dialog).getByLabelText('Name') as HTMLInputElement).readOnly).toBe(true);

      fireEvent.click(within(dialog).getByTitle('Copy to Clipboard'));
      await vi.waitFor(() => expect(writeText).toHaveBeenCalledWith(apiKeys[1].key));
      expect(await within(dialog).findByText('Copied to clipboard')).toBeTruthy();

      fireEvent.click(within(dialog).getByLabelText('Enable'));
      fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
      await vi.waitFor(() => expect(bodies(fetchMock, '/apikeys/k2', 'PUT')).toEqual([{ enabled: true }]));
      await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
      noKeyInUrls(fetchMock);
    } finally {
      delete (navigator as { clipboard?: unknown }).clipboard;
    }
  });

  it('adds a key by name, enabled when asked', async () => {
    const fetchMock = mockApi((method, path) => {
      if (path === '/apikeys' && method === 'GET') return apiKeys;
      if (path === '/apikeys' && method === 'POST') return { ...apiKeys[1], id: 'k3', name: 'Radarr' };
      if (path === '/apikeys/k3' && method === 'PUT') return { ...apiKeys[1], id: 'k3', name: 'Radarr', enabled: true };
      return undefined;
    });
    renderAt('/settings/apikeys');
    fireEvent.click(await screen.findByLabelText('Add API Key'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Add API Key')).toBeTruthy();
    // a new key has no key to show yet
    expect(within(dialog).queryByLabelText('API Key')).toBeNull();
    const saveButton = within(dialog).getByRole('button', { name: 'Save' }) as HTMLButtonElement;
    expect(saveButton.disabled).toBe(true);

    fireEvent.change(within(dialog).getByLabelText('Name'), { target: { value: ' Radarr ' } });
    fireEvent.click(within(dialog).getByLabelText('Enable'));
    fireEvent.click(saveButton);
    await vi.waitFor(() => expect(bodies(fetchMock, '/apikeys/k3', 'PUT')).toEqual([{ enabled: true }]));
    expect(bodies(fetchMock, '/apikeys', 'POST')).toEqual([{ name: 'Radarr' }]);
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('shows why a key could not be added, in its modal', async () => {
    mockApi((method, path) => (path === '/apikeys' && method === 'GET' ? apiKeys : undefined));
    renderAt('/settings/apikeys');
    fireEvent.click(await screen.findByLabelText('Add API Key'));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Name'), { target: { value: 'Radarr' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(await within(dialog).findByText('not found')).toBeTruthy();
  });

  it('deletes a key from its modal after the warning', async () => {
    const fetchMock = mockApi((method, path) => {
      if (path === '/apikeys' && method === 'GET') return apiKeys;
      if (path === '/apikeys/k1' && method === 'DELETE') return {};
      return undefined;
    });
    renderAt('/settings/apikeys');
    fireEvent.click(await screen.findByLabelText('Edit API Key, Prowlarr'));
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Delete' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Delete API Key')).toBeTruthy();
    expect(within(dialog).getByText(/'Prowlarr'\? What uses it can no longer log in\./)).toBeTruthy();
    expect(requests(fetchMock, '/apikeys', 'DELETE')).toHaveLength(0);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await vi.waitFor(() =>
      expect(requests(fetchMock, '/apikeys', 'DELETE').map((url) => url.pathname)).toEqual(['/api/v1/apikeys/k1'])
    );
    noKeyInUrls(fetchMock);
  });
});

const server = { guid: 's1', name: 'irc.example.org', port: 6667, enabled: true, connected: true, channelCount: 2 };

describe('NetworksPage', () => {
  it('shows a card per server, linking to its channels, and the network definitions', async () => {
    mockApi((method, path) => {
      if (path === '/servers' && method === 'GET') {
        return [server, { ...server, guid: 's2', name: 'irc.example.net', connected: false, errorCode: 'connectionRefused', channelCount: 1 }];
      }
      if (path === '/networks') {
        return [{ id: 'example', file: 'example.json', name: 'Example', host: 'irc.example.org', port: 6697, tls: true, channels: ['#example', '#example-film'], xdccEu: true, search: false, hasNickServPassword: false }];
      }
      return undefined;
    });
    renderAt('/networks');
    const link = await screen.findByLabelText('Channels of irc.example.org');
    expect(link.getAttribute('href')).toBe('/networks/s1');
    const card = link.parentElement as HTMLElement;
    expect([...card.querySelectorAll('span')].map((span) => span.textContent)).toEqual(
      expect.arrayContaining(['Enabled', 'Connected', 'Port 6667', '2 channels'])
    );
    expect(within(screen.getByLabelText('Channels of irc.example.net').parentElement as HTMLElement).getByText('Not connected: connectionRefused')).toBeTruthy();
    expect(screen.getByText('1 channel')).toBeTruthy();

    expect(await screen.findByText('Example')).toBeTruthy();
    expect(screen.getByText('Network Definitions')).toBeTruthy();
    expect(screen.getByText('#example #example-film')).toBeTruthy();
    expect(screen.getByText(/NickServ password: not set/)).toBeTruthy();
  });

  it('adds a server from its modal', async () => {
    const fetchMock = mockApi((method, path) => {
      if (path === '/servers' && method === 'GET') return [server];
      if (path === '/servers' && method === 'POST') return { ...server, guid: 's2', name: 'ircs://irc.example.net', port: 6697 };
      return undefined;
    });
    renderAt('/networks');
    fireEvent.click(await screen.findByLabelText('Add Server'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Add Server')).toBeTruthy();
    const saveButton = within(dialog).getByRole('button', { name: 'Save' }) as HTMLButtonElement;

    fireEvent.change(within(dialog).getByLabelText('Server'), { target: { value: 'ircs://irc.example.net' } });
    const port = within(dialog).getByLabelText('Port') as HTMLInputElement;
    expect(port.placeholder).toBe('6697');
    fireEvent.change(port, { target: { value: '70000' } });
    expect(within(dialog).getByText('A whole number from 1 to 65535')).toBeTruthy();
    expect(saveButton.disabled).toBe(true);

    fireEvent.change(port, { target: { value: '' } });
    fireEvent.click(saveButton);
    await vi.waitFor(() => expect(bodies(fetchMock, '/servers', 'POST')).toEqual([{ name: 'ircs://irc.example.net' }]));
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });
});

describe('ChannelsPage', () => {
  const channels = [
    { guid: 'c1', serverGuid: 's1', name: '#example', enabled: true, connected: true, userCount: 214, topic: 'Welcome to #example', errorCode: null, botCount: 31, askForVersion: false },
    { guid: 'c2', serverGuid: 's1', name: '#example-vip', enabled: true, connected: false, userCount: 0, topic: null, errorCode: 474, botCount: 0, askForVersion: false },
  ];
  const bot = {
    guid: 'b1', channelGuid: 'c1', name: 'EX|Film|01', enabled: true, connected: true, state: 'active', queuePosition: 0, queueTime: 0,
    speed: 2400000, packetCount: 42, lastMessage: null, lastMessageTime: null, lastContact: new Date().toISOString(),
    infoSpeedCurrent: 0, infoSpeedMax: 3145728, infoSlotCurrent: 2, infoSlotTotal: 5, infoQueueCurrent: 3, infoQueueTotal: 20,
    hasNetworkProblems: false, offersPassiveDccOnly: false,
  };
  const bots = [
    bot,
    { ...bot, guid: 'b2', name: 'EX|Serie|01', state: 'waiting', speed: 0, queuePosition: 3, queueTime: 1260, lastMessage: 'Queued 21m, in position 3 of 20' },
    { ...bot, guid: 'b3', name: 'EX|Doc|01', connected: false, state: 'idle', speed: 0, lastContact: null, infoSlotTotal: 0, infoQueueTotal: 0, offersPassiveDccOnly: true },
  ];
  const channelsApi = (method: string, path: string, body?: unknown) => {
    if (path === '/servers') return [server];
    if (path === '/servers/s1' && method === 'PUT') return { ...server, ...(body as object) };
    if (path === '/channels?server=s1') return channels;
    if (path === '/bots?channel=c1') return bots;
    if (path.startsWith('/channels/') && method === 'PUT') return { ...channels[0], ...(body as object) };
    if (method === 'POST' || method === 'DELETE') return {};
    if (path === '/networks') return [];
    return undefined;
  };

  it('lists the channels of a server and disables one', async () => {
    const fetchMock = mockApi(channelsApi);
    renderAt('/networks/s1');
    expect(await screen.findByText('#example')).toBeTruthy();
    expect(screen.getByText('214')).toBeTruthy();
    expect(screen.getByText('Welcome to #example')).toBeTruthy();
    expect(screen.getByTitle('Not joined: banned')).toBeTruthy();
    expect(screen.getByText('Ask Versions')).toBeTruthy();
    // the server in the heading, as Sonarr's pages name what they show; no back link
    expect(screen.getByText('irc.example.org:6667', { exact: false })).toBeTruthy();
    expect(screen.queryByText('All servers')).toBeNull();

    fireEvent.click(screen.getAllByTitle('Enabled: click to disable')[0]);
    await vi.waitFor(() => expect(bodies(fetchMock, '/channels/c1', 'PUT')).toEqual([{ enabled: false }]));
  });

  it('shows the bots of a channel in a modal, from its bot count', async () => {
    const fetchMock = mockApi(channelsApi);
    renderAt('/networks/s1');
    fireEvent.click(await screen.findByLabelText('Bots of #example'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Bots')).toBeTruthy();
    expect(within(dialog).getByText('#example')).toBeTruthy();
    const row = (name: string) => within(dialog).getByText(name).closest('tr') as HTMLElement;
    expect(await within(dialog).findByText('EX|Film|01')).toBeTruthy();
    expect(requests(fetchMock, '/bots')[0].searchParams.get('channel')).toBe('c1');

    // what XG does with it, and what the bot announced
    expect(within(row('EX|Film|01')).getByText('Downloading 2.3 MiB/s')).toBeTruthy();
    expect(within(row('EX|Film|01')).getByText('42')).toBeTruthy();
    expect(within(row('EX|Film|01')).getByText('2 of 5 free')).toBeTruthy();
    expect(within(row('EX|Film|01')).getByText('3 of 20')).toBeTruthy();
    expect(within(row('EX|Film|01')).getByText('record 3.0 MiB/s')).toBeTruthy();
    expect(within(row('EX|Serie|01')).getByText('Queued #3 · 00:21:00')).toBeTruthy();
    expect(within(row('EX|Serie|01')).getByText('Queued 21m, in position 3 of 20')).toBeTruthy();
    expect(within(row('EX|Doc|01')).getByText('Offline')).toBeTruthy();
    expect(within(row('EX|Doc|01')).getByText('Passive DCC only')).toBeTruthy();

    fireEvent.click(within(dialog).getByText('Close'));
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('adds a channel from the dashed row', async () => {
    const fetchMock = mockApi(channelsApi);
    renderAt('/networks/s1');
    await screen.findByText('#example');
    fireEvent.click(screen.getByText('Add Channel'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('irc.example.org')).toBeTruthy();
    fireEvent.change(within(dialog).getByLabelText('Channel'), { target: { value: ' #example-new ' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await vi.waitFor(() =>
      expect(bodies(fetchMock, '/channels', 'POST')).toEqual([{ serverGuid: 's1', name: '#example-new' }])
    );
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('adds a channel with a message after join, and edits the message', async () => {
    const fetchMock = mockApi((method, path, body) =>
      path === '/channels?server=s1'
        ? [{ ...channels[0], messageAfterConnect: '!rules' }, channels[1]]
        : channelsApi(method, path, body)
    );
    renderAt('/networks/s1');
    await screen.findByText('#example');
    fireEvent.click(screen.getByText('Add Channel'));
    let dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Channel'), { target: { value: '#example-new' } });
    const message = within(dialog).getByLabelText('Message After Join');
    // one IRC line: bytes, not characters
    fireEvent.change(message, { target: { value: 'à'.repeat(201) } });
    expect(within(dialog).getByText('At most 400 bytes: an accent counts 2, an emoji 4')).toBeTruthy();
    expect((within(dialog).getByRole('button', { name: 'Save' }) as HTMLButtonElement).disabled).toBe(true);
    fireEvent.change(message, { target: { value: '!list' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await vi.waitFor(() =>
      expect(bodies(fetchMock, '/channels', 'POST')).toEqual([{ serverGuid: 's1', name: '#example-new', messageAfterConnect: '!list' }])
    );
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    // the name stays, the message changes; empty clears it
    fireEvent.click(screen.getByLabelText('Edit Channel, #example'));
    dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Edit Channel')).toBeTruthy();
    expect((within(dialog).getByLabelText('Channel') as HTMLInputElement).readOnly).toBe(true);
    expect((within(dialog).getByLabelText('Message After Join') as HTMLInputElement).value).toBe('!rules');
    fireEvent.change(within(dialog).getByLabelText('Message After Join'), { target: { value: '' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await vi.waitFor(() => expect(bodies(fetchMock, '/channels/c1', 'PUT')).toEqual([{ messageAfterConnect: '' }]));
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('refuses a message IRC would take for more than one line', async () => {
    const { messageError } = await import('Network/EditChannelModal');
    expect(messageError('!list')).toBeUndefined();
    expect(messageError('a\r\nQUIT')).toBe('One line, without control characters');
    expect(messageError('\u0001VERSION\u0001')).toBe('One line, without control characters');
    expect(messageError('a'.repeat(400))).toBeUndefined();
    expect(messageError('😀'.repeat(101))).toBeTruthy();
  });

  it('deletes a channel only when confirmed', async () => {
    const fetchMock = mockApi(channelsApi);
    renderAt('/networks/s1');
    fireEvent.click((await screen.findAllByTitle('Delete Channel'))[1]);
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Delete Channel')).toBeTruthy();
    expect(within(dialog).getByText("Are you sure you want to leave and delete the channel '#example-vip'?")).toBeTruthy();
    fireEvent.click(within(dialog).getByText('Cancel'));
    expect(requests(fetchMock, '/channels', 'DELETE')).toHaveLength(0);

    fireEvent.click(screen.getAllByTitle('Delete Channel')[1]);
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Delete' }));
    await vi.waitFor(() =>
      expect(requests(fetchMock, '/channels', 'DELETE').map((url) => url.pathname)).toEqual(['/api/v1/channels/c2'])
    );
  });

  it('disables the server and deletes it from the toolbar', async () => {
    const fetchMock = mockApi(channelsApi);
    renderAt('/networks/s1');
    await screen.findByText('#example');

    fireEvent.click(screen.getByTitle('Disable Server'));
    await vi.waitFor(() => expect(bodies(fetchMock, '/servers/s1', 'PUT')).toEqual([{ enabled: false }]));

    fireEvent.click(screen.getByTitle('Delete'));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Delete Server')).toBeTruthy();
    expect(within(dialog).getByText("Are you sure you want to delete the server 'irc.example.org' and its channels?")).toBeTruthy();
    expect(requests(fetchMock, '/servers', 'DELETE')).toHaveLength(0);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await vi.waitFor(() =>
      expect(requests(fetchMock, '/servers', 'DELETE').map((url) => url.pathname)).toEqual(['/api/v1/servers/s1'])
    );
    // back to the servers
    expect(await screen.findByText('Servers')).toBeTruthy();
  });
});
