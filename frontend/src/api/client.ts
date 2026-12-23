import type { AuthResponse } from './types';

/**
 * Small fetch wrapper for the Task Management API.
 *
 * Security notes:
 * - The access token lives only in memory (never localStorage/sessionStorage), so an injected script
 *   cannot read it from storage and it disappears when the tab closes.
 * - The refresh token is an HttpOnly cookie the browser sends only to /api/v1/auth; JavaScript never sees it.
 * - Refresh and logout send the X-Requested-With header the API requires as a CSRF guard.
 * - Concurrent 401s share one refresh request, because each refresh rotates (and invalidates) the cookie.
 */

export const API_BASE = '/api/v1';
const CSRF_HEADER = 'X-Requested-With';
const CSRF_VALUE = 'XMLHttpRequest';

export class ApiError extends Error {
  readonly status: number;
  readonly fieldErrors: Readonly<Record<string, string[]>>;

  constructor(status: number, message: string, fieldErrors: Record<string, string[]> = {}) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.fieldErrors = fieldErrors;
  }

  get isNotFound(): boolean {
    return this.status === 404;
  }

  get isConflict(): boolean {
    return this.status === 409;
  }
}

type SessionListener = (session: AuthResponse | null) => void;

let accessToken: string | null = null;
let refreshInFlight: Promise<AuthResponse | null> | null = null;
const listeners = new Set<SessionListener>();

export function setSession(session: AuthResponse | null): void {
  accessToken = session?.accessToken ?? null;
  listeners.forEach((listener) => listener(session));
}

export function hasAccessToken(): boolean {
  return accessToken !== null;
}

/** Called with the new session after a silent refresh, or null when the session ended. */
export function onSessionChange(listener: SessionListener): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

const FALLBACK_MESSAGES: Record<number, string> = {
  400: 'Please check the highlighted fields.',
  401: 'Your session has ended. Please sign in again.',
  403: 'You do not have permission to do that.',
  404: 'We could not find what you were looking for.',
  409: 'Someone else changed this in the meantime. Reload and try again.',
  429: 'Too many requests. Wait a minute and try again.',
};

function toCamelCase(key: string): string {
  return key.length === 0 ? key : key.charAt(0).toLowerCase() + key.slice(1);
}

async function toApiError(response: Response): Promise<ApiError> {
  let title: string | undefined;
  const fieldErrors: Record<string, string[]> = {};
  const contentType = response.headers.get('content-type') ?? '';

  if (contentType.includes('json')) {
    try {
      const body = (await response.json()) as { title?: unknown; errors?: unknown };
      if (typeof body.title === 'string') {
        title = body.title;
      }
      if (body.errors && typeof body.errors === 'object') {
        for (const [key, value] of Object.entries(body.errors as Record<string, unknown>)) {
          if (Array.isArray(value)) {
            fieldErrors[toCamelCase(key)] = value.filter((v): v is string => typeof v === 'string');
          }
        }
      }
    } catch {
      // Not valid JSON: fall back to the generic message below.
    }
  }

  const generic = FALLBACK_MESSAGES[response.status] ?? 'Something went wrong. Please try again.';
  // ASP.NET's default validation title is not user friendly; show our own text for 400s with field errors.
  const message =
    response.status === 400 && Object.keys(fieldErrors).length > 0 ? generic : (title ?? generic);
  return new ApiError(response.status, message, fieldErrors);
}

async function parseBody<T>(response: Response): Promise<T> {
  if (response.status === 204 || response.headers.get('content-length') === '0') {
    return undefined as T;
  }
  return (await response.json()) as T;
}

/** Rotates the refresh cookie and returns a new session, or null if there is no valid session. */
export function refreshSession(): Promise<AuthResponse | null> {
  refreshInFlight ??= (async () => {
    try {
      const response = await fetch(`${API_BASE}/auth/refresh`, {
        method: 'POST',
        credentials: 'same-origin',
        headers: { [CSRF_HEADER]: CSRF_VALUE, Accept: 'application/json' },
      });
      if (!response.ok) {
        setSession(null);
        return null;
      }
      const session = (await response.json()) as AuthResponse;
      setSession(session);
      return session;
    } catch {
      // Network error: keep the current state, the caller decides what to show.
      return null;
    } finally {
      refreshInFlight = null;
    }
  })();
  return refreshInFlight;
}

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  body?: unknown;
  signal?: AbortSignal;
  /** Auth endpoints (login, register) must not trigger a refresh on 401. */
  skipRefresh?: boolean;
  csrf?: boolean;
}

async function send(path: string, options: RequestOptions): Promise<Response> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }
  if (accessToken) {
    headers.Authorization = `Bearer ${accessToken}`;
  }
  if (options.csrf) {
    headers[CSRF_HEADER] = CSRF_VALUE;
  }

  return fetch(`${API_BASE}${path}`, {
    method: options.method ?? 'GET',
    headers,
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
    credentials: 'same-origin',
    signal: options.signal,
  });
}

export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  let response: Response;
  try {
    response = await send(path, options);
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') {
      throw error;
    }
    throw new ApiError(0, 'Cannot reach the server. Check your connection and try again.');
  }

  if (response.status === 401 && !options.skipRefresh) {
    const session = await refreshSession();
    if (session) {
      response = await send(path, options);
    }
  }

  if (!response.ok) {
    throw await toApiError(response);
  }
  return parseBody<T>(response);
}

export function buildQuery(params: object): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '') {
      search.set(key, String(value));
    }
  }
  const text = search.toString();
  return text ? `?${text}` : '';
}
