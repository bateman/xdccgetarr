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

  return wrong === undefined ? undefined : `Not a network like 192.168.0.0/16 or fd00::/8: ${wrong}`;
}

// Trusted Host Names: exact names XG is opened under, like xg.home.lan. No ports, no
// wildcards; addresses, localhost and names without dots skip the login already.
export const MAX_HOST_NAMES = 20;

const LABEL = /^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$/i;

export function hostNameError(entry: string): string | undefined {
  const name = entry.replace(/\.$/, '');
  const labels = name.split('.');

  if (name.length === 0 || name.length > 253 || !labels.every((label) => LABEL.test(label))) {
    return `Not a host name like xg.home.lan: ${entry}`;
  }

  if (/^\d+$/.test(labels[labels.length - 1])) {
    return `An address skips the login already: ${entry}`;
  }

  if (labels.length === 1 || labels[labels.length - 1].toLowerCase() === 'localhost') {
    return `A name without dots or localhost skips the login already: ${entry}`;
  }

  return undefined;
}

// Allowed Hosts: names with or without dots (xg, localhost, xg.home.lan) and addresses,
// IPv6 bare or in brackets; written as XG compares them.
export const MAX_ALLOWED_HOSTS = 50;

export function normalizeAllowedHost(entry: string): string {
  const host = entry.toLowerCase().replace(/\.$/, '');

  return /^\[.*:.*\]$/.test(host) ? host.slice(1, -1) : host;
}

export function allowedHostError(entry: string): string | undefined {
  const host = normalizeAllowedHost(entry);
  const labels = host.split('.');

  if (isIpv4(host) || (isIpv6(host) && !host.includes('/'))) {
    return undefined;
  }

  if (host.length === 0 || host.length > 253 || !labels.every((label) => LABEL.test(label)) || /^\d+$/.test(labels[labels.length - 1])) {
    return `Not a host name like xg or xg.home.lan, or an IP address: ${entry}`;
  }

  return undefined;
}

export function allowedHostsError(hosts: string[]): string | undefined {
  if (hosts.length > MAX_ALLOWED_HOSTS) {
    return `At most ${MAX_ALLOWED_HOSTS} hosts`;
  }

  return hosts.map(allowedHostError).find(Boolean);
}

export function hostNamesError(names: string[]): string | undefined {
  if (names.length > MAX_HOST_NAMES) {
    return `At most ${MAX_HOST_NAMES} names`;
  }

  return names.map(hostNameError).find(Boolean);
}
