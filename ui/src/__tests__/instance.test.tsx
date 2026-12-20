import { afterEach, describe, expect, it, vi } from 'vitest';
import { readInstanceName, readUrlBase } from 'Utilities/instance';

afterEach(() => {
  vi.unstubAllGlobals();
  vi.resetModules();
  document.head.querySelectorAll('base').forEach((base) => base.remove());
});

describe('the URL base and the instance name', () => {
  const page = (html: string) => new DOMParser().parseFromString(html, 'text/html');

  it('are what XG wrote into index.html', () => {
    expect(readUrlBase(page('<head><base href="/xg/"><title>Den</title></head>'))).toBe('/xg');
    expect(readUrlBase(page('<head><base href="/a/b/"></head>'))).toBe('/a/b');
    expect(readUrlBase(page('<head><base href="/"></head>'))).toBe('');
    // no base, or none XG wrote: /
    expect(readUrlBase(page('<head></head>'))).toBe('');
    expect(readUrlBase(page('<head><base href="https://elsewhere.example/"></head>'))).toBe('');
    expect(readInstanceName(page('<head><title> Den </title></head>'))).toBe('Den');
    expect(readInstanceName(page('<head><title></title></head>'))).toBe('XDCCGetarr');
  });

  it('put the API below the URL base', async () => {
    const base = document.createElement('base');
    base.setAttribute('href', '/xg/');
    document.head.appendChild(base);
    vi.resetModules();
    const client = await import('Api/client');
    expect(client.API_ROOT).toBe('/xg/api/v1');
    const fetchMock = vi.fn(async () => new Response('[]', { status: 200 }));
    vi.stubGlobal('fetch', fetchMock);
    await client.api('GET', '/servers');
    expect(fetchMock.mock.calls[0]).toContain('/xg/api/v1/servers');
  });
});
