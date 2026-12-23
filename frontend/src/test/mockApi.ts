import { vi } from 'vitest';
import type { AuthResponse, Task, UserProfile } from '../api/types';

type Handler = (request: {
  url: URL;
  method: string;
  body: unknown;
  headers: Headers;
}) => Response | Promise<Response>;

export function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
}

export function problem(status: number, title: string, errors?: Record<string, string[]>): Response {
  return new Response(JSON.stringify({ status, title, errors }), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  });
}

/**
 * Replaces fetch with a small router: keys are "METHOD /path" (path without the /api/v1 prefix).
 * Unknown routes fail the test loudly. Returns the list of calls for assertions.
 */
export function mockApi(routes: Record<string, Handler>) {
  const calls: { method: string; path: string; search: string; headers: Headers; body: unknown }[] = [];
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init: RequestInit = {}) => {
    const url = new URL(String(input), 'http://localhost');
    const method = (init.method ?? 'GET').toUpperCase();
    const path = url.pathname.replace(/^\/api\/v1/, '');
    const headers = new Headers(init.headers);
    const body = typeof init.body === 'string' ? JSON.parse(init.body) : undefined;
    calls.push({ method, path, search: url.search, headers, body });
    const handler =
      routes[`${method} ${path}`] ??
      Object.entries(routes).find(([key]) => {
        const [m, pattern] = key.split(' ');
        return (
          m === method &&
          pattern?.includes(':') &&
          new RegExp(`^${pattern.replace(/:[^/]+/g, '[^/]+')}$`).test(path)
        );
      })?.[1];
    if (!handler) {
      throw new Error(`Unexpected request ${method} ${path}`);
    }
    return handler({ url, method, body, headers });
  });
  vi.stubGlobal('fetch', fetchMock);
  return { calls, fetchMock };
}

export const adminUser: UserProfile = {
  id: '11111111-1111-1111-1111-111111111111',
  fullName: 'Ayesha Khan',
  email: 'ayesha@example.com',
  userName: 'ayesha',
  role: 'Admin',
};

export const memberUser: UserProfile = {
  id: '22222222-2222-2222-2222-222222222222',
  fullName: 'Bilal Ahmed',
  email: 'bilal@example.com',
  userName: 'bilal',
  role: 'User',
};

export function session(user: UserProfile = memberUser, token = 'token-1'): AuthResponse {
  return {
    accessToken: token,
    tokenType: 'Bearer',
    expiresAt: new Date(Date.now() + 900_000).toISOString(),
    user,
  };
}

export function makeTask(overrides: Partial<Task> = {}): Task {
  return {
    id: '33333333-3333-3333-3333-333333333333',
    title: 'Write tests',
    description: 'Cover the API client.',
    status: 'Pending',
    priority: 'High',
    dueDate: null,
    category: { id: '44444444-4444-4444-4444-444444444444', name: 'Work' },
    createdBy: { id: memberUser.id, fullName: memberUser.fullName },
    assignedTo: null,
    createdAt: '2026-12-20T10:00:00Z',
    updatedAt: null,
    rowVersion: 'AAAAAAAAB9E=',
    ...overrides,
  };
}
