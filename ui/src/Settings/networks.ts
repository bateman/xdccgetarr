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
