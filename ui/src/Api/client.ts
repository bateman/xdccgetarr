// XDCCGetarr's /api/v1: cookie login, JSON, and the header XG wants on every
// request but the login (its CSRF guard). Below the URL base XG serves the UI at.
import { URL_BASE } from 'Utilities/instance';

export const API_ROOT = `${URL_BASE}/api/v1`;

export class ApiError extends Error {
  status: number;

  constructor(status: number, message: string) {
    super(message);
    this.status = status;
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

    try {
      const error = (await response.json()) as { message?: string };
      message = error.message ?? message;
    } catch {
      // not JSON: keep the status text
    }

    throw new ApiError(response.status, message);
  }

  if (response.status === 204) {
    return undefined as T;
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
