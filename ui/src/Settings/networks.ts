// The lists of Settings › General › Security: networks in CIDR notation, IPv4
// (192.168.0.0/16) or IPv6 (fd00::/8), or single addresses. XG checks them again
// and names what it does not take; this only catches typos before Save.

export function parseNetworks(text: string): string[] {
  return text
    .split(/[\s,;]+/)
    .map((entry) => entry.trim())
    .filter(Boolean);
}

const IPV4 = /^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$/;

function isIpv4(address: string) {
  const parts = IPV4.exec(address);

  return !!parts && parts.slice(1).every((part) => Number(part) <= 255);
}

function isIpv6(address: string) {
  // loose: XG's parser has the last word
  return address.includes(':') && /^[0-9a-f:.]+$/i.test(address) && !address.includes(':::');
}

export function isNetwork(entry: string): boolean {
  const [address, prefix, extra] = entry.split('/');

  if (extra !== undefined) {
    return false;
  }

  const v4 = isIpv4(address);

  if (!v4 && !isIpv6(address)) {
    return false;
  }

  if (prefix === undefined) {
    return true;
  }

  return /^\d{1,3}$/.test(prefix) && Number(prefix) <= (v4 ? 32 : 128);
}

export function networksError(networks: string[]): string | undefined {
  const wrong = networks.find((entry) => !isNetwork(entry));

  if (wrong !== undefined) {
    return `Not a network like 192.168.0.0/16 or fd00::/8: ${wrong}`;
  }

  // the Trusted Networks are reverse proxies: never every address
  const every = networks.find((entry) => entry.split('/')[1] === '0' || /^::ffff:0(\.0){3}\/96$/i.test(entry));

  return every === undefined ? undefined : `Every address, not a reverse proxy: ${every}`;
}

const LABEL = /^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$/i;

// Allowed Hosts: names with or without dots (xg, localhost, xg.example.com), addresses (IPv6
// bare or in brackets), *.example.com for the names below it and * for any; written as XG
// compares them.
export const MAX_ALLOWED_HOSTS = 50;

export function normalizeAllowedHost(entry: string): string {
  const host = entry.toLowerCase().replace(/\.$/, '');

  return /^\[.*:.*\]$/.test(host) ? host.slice(1, -1) : host;
}

export function allowedHostError(entry: string): string | undefined {
  const host = normalizeAllowedHost(entry);

  if (entry.trim() === '*' || isIpv4(host) || (isIpv6(host) && !host.includes('/'))) {
    return undefined;
  }

  const name = host.startsWith('*.') ? host.slice(2) : host;
  const labels = name.split('.');

  if (name.length === 0 || name.length > 253 || !labels.every((label) => LABEL.test(label)) || /^\d+$/.test(labels[labels.length - 1])) {
    return `Not a host name like xg or xg.example.com, *.example.com, an IP address or *: ${entry}`;
  }

  return undefined;
}

export function allowedHostsError(hosts: string[]): string | undefined {
  if (hosts.length > MAX_ALLOWED_HOSTS) {
    return `At most ${MAX_ALLOWED_HOSTS} hosts`;
  }

  return hosts.map(allowedHostError).find(Boolean);
}
