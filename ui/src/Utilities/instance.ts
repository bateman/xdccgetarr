// Where and as what XG serves the interface (Settings › General › Host): XG writes
// the URL base into the <base href> of index.html, which its files are linked
// relative to, and the instance name into its <title>.

export const DEFAULT_INSTANCE_NAME = 'XDCCGetarr';

// '' at /, '/xg' below the URL base /xg
export function readUrlBase(doc: Document = document): string {
  const href = doc.querySelector('base')?.getAttribute('href') ?? '/';

  return href.startsWith('/') ? href.replace(/\/+$/, '') : '';
}

export function readInstanceName(doc: Document = document): string {
  return doc.title.trim() || DEFAULT_INSTANCE_NAME;
}

// read once, before any page changes the title
export const URL_BASE = readUrlBase();
export const INSTANCE_NAME = readInstanceName();
