import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, within } from '@testing-library/react';
import React from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createQueryClient, ROUTES } from 'App/App';

const downloads = {
  logLevel: 'info',
  readyPath: '/downloads/',
  tempPath: '/config/temp/',
  categoryFolders: [
    { category: 'tv', folder: 'tv' },
    { category: 'movies', folder: 'Movies/XDCC' },
  ],
  allCategoryFolders: false,
  minimumFreeSpace: 100,
  passiveDccPorts: '50000-50004',
  passiveDccPortsFile: '',
  passiveDccAddress: '',
  passiveDccAddressUrl: '',
  passiveDccDetectedAddress: '203.0.113.7',
  fromEnvironment: [] as string[],
};

describe('Settings › Downloads', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    window.localStorage.clear();
  });

  function mockApi(initial: Record<string, unknown> = {}, answer?: (body: Record<string, unknown>) => Response | undefined) {
    let config: Record<string, unknown> = { ...downloads, ...initial };
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      const path = new URL(url, 'http://localhost').pathname.replace('/api/v1', '');
      const method = init?.method ?? 'GET';
      const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });
      if (path === '/auth') return json({ loggedIn: true });
      if (path === '/health') return json([]);
      if (path === '/config' && method === 'GET') return json(config);
      if (path === '/config' && method === 'PUT') {
        const body = JSON.parse(String(init?.body));
        const refused = answer?.(body);
        if (refused) return refused;
        config = { ...config, ...body };
        return json(config);
      }
      return json({ message: 'not found' }, 404);
    });
    vi.stubGlobal('fetch', fetchMock);
    return fetchMock;
  }

  const puts = (fetchMock: ReturnType<typeof mockApi>) =>
    fetchMock.mock.calls
      .filter(([url, init]) => String(url).endsWith('/config') && init?.method === 'PUT')
      .map(([, init]) => JSON.parse(String(init?.body)));

  function renderAt(path: string) {
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={createMemoryRouter(ROUTES, { initialEntries: [path] })} />
      </QueryClientProvider>
    );
  }

  const save = () => (screen.queryByTitle('Save Changes') ?? screen.getByTitle('No Changes')) as HTMLButtonElement;
  const input = (label: string) => screen.getByLabelText(label) as HTMLInputElement;

  it('comes before Connect, in the menu and the settings', async () => {
    mockApi();
    renderAt('/settings');
    const titles = (await screen.findAllByRole('heading', { level: 2 })).map((h) => h.textContent);
    expect(titles.indexOf('Downloads')).toBe(titles.indexOf('Connect') - 1);
    const links = screen.getAllByRole('link').map((link) => link.getAttribute('href'));
    expect(links.indexOf('/settings/downloads')).toBeLessThan(links.indexOf('/settings/connect'));
  });

  it('holds the folders, the category folders and passive DCC; General no longer has the folders', async () => {
    const fetchMock = mockApi();
    renderAt('/settings/downloads');

    expect((await screen.findByLabelText('Download Folder') as HTMLInputElement).value).toBe('/downloads/');
    // the table, as Sonarr's Remote Path Mappings
    expect(screen.getByText('Category Folders')).toBeTruthy();
    expect(screen.getByText('Movies/XDCC')).toBeTruthy();
    expect(screen.getByLabelText('Edit Category Folder, movies')).toBeTruthy();
    expect(input('Ports').value).toBe('50000-50004');
    expect(screen.getByText(/Detected: 203\.0\.113\.7/)).toBeTruthy();
    // advanced: the Temporary Folder, the Ports File and the Address Service
    expect(screen.queryByLabelText('Temporary Folder')).toBeNull();
    expect(screen.queryByLabelText('Ports File')).toBeNull();
    fireEvent.click(screen.getByTitle('Hidden, click to show'));
    expect(input('Temporary Folder').value).toBe('/config/temp/');
    expect(input('Address Service')).toBeTruthy();
    // the folders keep their restart notes
    expect(screen.getAllByText('Requires restart to take effect')).toHaveLength(2);

    fireEvent.change(input('Public Address'), { target: { value: '192.168.1' } });
    expect(screen.getByText('An IPv4 address of four dotted numbers, or empty to look it up')).toBeTruthy();
    fireEvent.change(input('Public Address'), { target: { value: '203.0.113.9' } });
    fireEvent.click(screen.getByLabelText('Folder for Every Category'));
    fireEvent.change(input('Address Service'), { target: { value: 'ftp://ip.example.org' } });
    expect(screen.getByText('An http or https URL')).toBeTruthy();
    expect(save().disabled).toBe(true);
    fireEvent.change(input('Address Service'), { target: { value: '' } });
    fireEvent.click(save());
    await vi.waitFor(() => expect(puts(fetchMock)).toEqual([{ passiveDccAddress: '203.0.113.9', allCategoryFolders: true }]));
  });

  it("has Sonarr's Minimum Free Space in the folders, in MB, at least 100", async () => {
    const fetchMock = mockApi();
    renderAt('/settings/downloads');

    const field = (await screen.findByLabelText('Minimum Free Space')) as HTMLInputElement;
    expect(field.value).toBe('100');
    expect(field.type).toBe('number');
    expect(screen.getByText('Prevent import if it would leave less than this amount of disk space available')).toBeTruthy();
    expect(screen.getByText('MB')).toBeTruthy();
    // in the Folders section, after the folders
    const folders = field.closest('section') as HTMLElement;
    const labels = Array.from(folders.querySelectorAll('label')).map((label) => label.textContent);
    expect(labels).toContain('Download Folder');
    expect(labels).not.toContain('Ports');
    expect(labels.indexOf('Minimum Free Space')).toBeGreaterThan(labels.indexOf('Download Folder'));

    fireEvent.change(field, { target: { value: '99' } });
    expect(screen.getByText('A whole number from 100 to 2147483647')).toBeTruthy();
    expect(save().disabled).toBe(true);
    fireEvent.change(field, { target: { value: '2048' } });
    fireEvent.click(save());
    await vi.waitFor(() => expect(puts(fetchMock)).toEqual([{ minimumFreeSpace: 2048 }]));
  });

  it('adds, edits and deletes a category folder in its modal, saved at once', async () => {
    const fetchMock = mockApi();
    renderAt('/settings/downloads');

    fireEvent.click(await screen.findByText('Add Category Folder'));
    let dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Add Category Folder')).toBeTruthy();
    fireEvent.change(within(dialog).getByLabelText('Category'), { target: { value: 'TV' } });
    fireEvent.change(within(dialog).getByLabelText('Folder'), { target: { value: '../tv' } });
    fireEvent.click(within(dialog).getByText('Save'));
    // checked as XG does, nothing sent
    expect(within(dialog).getByText('This category has a folder already')).toBeTruthy();
    expect(within(dialog).getByText("Relative to the Download Folder: not absolute, and without '..'")).toBeTruthy();
    expect(puts(fetchMock)).toHaveLength(0);

    fireEvent.change(within(dialog).getByLabelText('Category'), { target: { value: 'anime' } });
    fireEvent.change(within(dialog).getByLabelText('Folder'), { target: { value: 'Anime' } });
    fireEvent.click(within(dialog).getByText('Save'));
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(puts(fetchMock)[0]).toEqual({
      categoryFolders: [...downloads.categoryFolders, { category: 'anime', folder: 'Anime' }],
    });
    expect(await screen.findByText('Anime')).toBeTruthy();
    // shown below the Download Folder, with a slash that is no part of what is saved
    expect(screen.getByTitle('/Anime').textContent).toBe('/Anime');

    fireEvent.click(screen.getByLabelText('Edit Category Folder, movies'));
    dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Edit Category Folder')).toBeTruthy();
    expect((within(dialog).getByLabelText('Folder') as HTMLInputElement).value).toBe('Movies/XDCC');
    expect((within(dialog).getByLabelText('Folder').parentElement as HTMLElement).textContent).toBe('/');
    fireEvent.change(within(dialog).getByLabelText('Folder'), { target: { value: 'films' } });
    fireEvent.click(within(dialog).getByText('Save'));
    await vi.waitFor(() => expect(puts(fetchMock)).toHaveLength(2));
    expect(puts(fetchMock)[1].categoryFolders[1]).toEqual({ category: 'movies', folder: 'films' });
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    fireEvent.click(screen.getByLabelText('Edit Category Folder, tv'));
    dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByText('Delete'));
    dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Delete Category Folder')).toBeTruthy();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await vi.waitFor(() => expect(puts(fetchMock)).toHaveLength(3));
    expect(puts(fetchMock)[2]).toEqual({
      categoryFolders: [
        { category: 'movies', folder: 'films' },
        { category: 'anime', folder: 'Anime' },
      ],
    });
  });

  it("shows XG's refusal in the modal and keeps it open", async () => {
    mockApi({}, (body) =>
      body.categoryFolders
        ? new Response(JSON.stringify({ message: "categoryFolders: the folder 'away' must stay below the Download Folder, also through a symbolic link" }), { status: 400 })
        : undefined
    );
    renderAt('/settings/downloads');
    fireEvent.click(await screen.findByText('Add Category Folder'));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Category'), { target: { value: 'anime' } });
    fireEvent.change(within(dialog).getByLabelText('Folder'), { target: { value: 'away' } });
    fireEvent.click(within(dialog).getByText('Save'));
    expect(await within(dialog).findByText(/must stay below the Download Folder/)).toBeTruthy();
    expect(screen.getByRole('dialog')).toBeTruthy();
  });

  it('shows what the environment sets read-only', async () => {
    mockApi({
      fromEnvironment: ['categoryFolders', 'allCategoryFolders', 'passiveDccPorts'],
      passiveDccDetectedAddress: null,
    });
    renderAt('/settings/downloads');
    expect(await screen.findByText('Set by XG_CATEGORY_FOLDERS in the environment')).toBeTruthy();
    expect(screen.queryByText('Add Category Folder')).toBeNull();
    expect(screen.queryByLabelText('Edit Category Folder, tv')).toBeNull();
    expect(screen.getByText('Set by XG_PASSIVE_DCC_PORTS in the environment')).toBeTruthy();
    expect(input('Ports').readOnly).toBe(true);
    expect(input('Public Address').readOnly).toBe(false);
    expect(screen.getByText(/Not detected yet/)).toBeTruthy();
  });
});
