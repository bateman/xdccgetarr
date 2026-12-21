// XDCCGetarr's /api/v1: cookie login, JSON, and the header XG wants on every
// request but the login (its CSRF guard). Below the URL base XG serves the UI at.
import { URL_BASE } from 'Utilities/instance';

export const API_ROOT = `${URL_BASE}/api/v1`;

export class ApiError extends Error {
  status: number;
  // the JSON XG answered with, if any: { message, ... }
  body?: Record<string, unknown>;

  constructor(status: number, message: string, body?: Record<string, unknown>) {
    super(message);
    this.status = status;
    this.body = body;
  }
}

type Method = 'GET' | 'POST' | 'PUT' | 'DELETE';

export async function api<T>(
  method: Method,
  path: string,
  body?: unknown
): Promise<T> {
  // XG wants the header on every route but the login (its CSRF guard)
  const headers: Record<string, string> = {
    Accept: 'application/json',
    'X-Requested-With': 'XDCCGetarr',
  };

  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  const response = await fetch(API_ROOT + path, {
    method,
    headers,
    credentials: 'same-origin',
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  if (!response.ok) {
    let message = response.statusText;
    let body: Record<string, unknown> | undefined;

    try {
      body = (await response.json()) as Record<string, unknown>;
      message = typeof body.message === 'string' ? body.message : message;
    } catch {
      // not JSON: keep the status text
    }

    throw new ApiError(response.status, message, body);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

// A file of the API as it is (a log file, a backup's zip): the same header and cookie as api()
export async function apiBlob(path: string): Promise<Blob> {
  const response = await fetch(API_ROOT + path, {
    headers: { 'X-Requested-With': 'XDCCGetarr' },
    credentials: 'same-origin',
  });

  if (!response.ok) {
    throw new ApiError(response.status, response.statusText);
  }

  return response.blob();
}

// A file as the whole body (a backup to restore), answered with JSON; the web password in a
// header, percent-encoded (a header is Latin-1), never in the query, which proxies log
export async function apiUpload<T>(path: string, file: Blob, password: string): Promise<T> {
  const response = await fetch(API_ROOT + path, {
    method: 'POST',
    headers: {
      Accept: 'application/json',
      'Content-Type': 'application/zip',
      'X-Requested-With': 'XDCCGetarr',
      'X-XG-Password': encodeURIComponent(password),
    },
    credentials: 'same-origin',
    body: file,
  });

  if (!response.ok) {
    let message = response.statusText;
    let body: Record<string, unknown> | undefined;

    try {
      body = (await response.json()) as Record<string, unknown>;
      message = typeof body.message === 'string' ? body.message : message;
    } catch {
      // not JSON: keep the status text
    }

    throw new ApiError(response.status, message, body);
  }

  return (await response.json()) as T;
}

export function query(params: Record<string, string | number | boolean | undefined>) {
  const search = new URLSearchParams();

  Object.entries(params).forEach(([key, value]) => {
    if (value !== undefined && value !== '') {
      search.set(key, String(value));
    }
  });

  const text = search.toString();

  return text ? `?${text}` : '';
}
