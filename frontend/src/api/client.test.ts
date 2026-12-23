import { describe, expect, it } from 'vitest';
import { json, mockApi, problem, session } from '../test/mockApi';
import {
  ApiError,
  apiRequest,
  buildQuery,
  hasAccessToken,
  onSessionChange,
  refreshSession,
  setSession,
} from './client';
import { authApi } from './endpoints';

describe('apiRequest', () => {
  it('sends the in-memory access token as a bearer header', async () => {
    setSession(session());
    const { calls } = mockApi({ 'GET /tasks/stats': () => json({ pending: 1 }) });

    await apiRequest('/tasks/stats');

    expect(calls[0]?.headers.get('Authorization')).toBe('Bearer token-1');
  });

  it('refreshes once on 401 and retries with the new token', async () => {
    setSession(session(undefined, 'expired'));
    let statsCalls = 0;
    const { calls } = mockApi({
      'GET /tasks/stats': ({ headers }) => {
        statsCalls++;
        return headers.get('Authorization') === 'Bearer fresh'
          ? json({ pending: 2 })
          : problem(401, 'Unauthorized');
      },
      'POST /auth/refresh': () => json(session(undefined, 'fresh')),
    });

    const result = await apiRequest<{ pending: number }>('/tasks/stats');

    expect(result.pending).toBe(2);
    expect(statsCalls).toBe(2);
    const refresh = calls.find((c) => c.path === '/auth/refresh');
    expect(refresh?.headers.get('X-Requested-With')).toBe('XMLHttpRequest');
  });

  it('shares one refresh between parallel 401 responses (the cookie rotates on every refresh)', async () => {
    setSession(session(undefined, 'expired'));
    let refreshes = 0;
    mockApi({
      'GET /tasks/stats': ({ headers }) =>
        headers.get('Authorization') === 'Bearer fresh' ? json({}) : problem(401, 'Unauthorized'),
      'POST /auth/refresh': async () => {
        refreshes++;
        await new Promise((r) => setTimeout(r, 10));
        return json(session(undefined, 'fresh'));
      },
    });

    await Promise.all([apiRequest('/tasks/stats'), apiRequest('/tasks/stats'), apiRequest('/tasks/stats')]);

    expect(refreshes).toBe(1);
  });

  it('ends the session when the refresh fails', async () => {
    setSession(session());
    const changes: unknown[] = [];
    const unsubscribe = onSessionChange((s) => changes.push(s));
    mockApi({
      'GET /tasks': () => problem(401, 'Unauthorized'),
      'POST /auth/refresh': () => problem(401, 'Invalid session'),
    });

    await expect(apiRequest('/tasks')).rejects.toMatchObject({ status: 401 });

    expect(hasAccessToken()).toBe(false);
    expect(changes).toContain(null);
    unsubscribe();
  });

  it('does not refresh for login failures', async () => {
    const { calls } = mockApi({ 'POST /auth/login': () => problem(401, 'Invalid credentials') });

    await expect(authApi.login('x', 'y')).rejects.toBeInstanceOf(ApiError);

    expect(calls.map((c) => c.path)).toEqual(['/auth/login']);
  });

  it('maps validation problems to camelCase field errors with a friendly message', async () => {
    mockApi({
      'POST /tasks': () =>
        problem(400, 'One or more validation errors occurred.', { Title: ['Title is required.'] }),
    });

    const error = await apiRequest('/tasks', { method: 'POST', body: {} }).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).fieldErrors).toEqual({ title: ['Title is required.'] });
    expect((error as ApiError).message).toBe('Please check the highlighted fields.');
  });

  it('turns network failures into a readable error', async () => {
    mockApi({
      'GET /tasks': () => {
        throw new TypeError('Failed to fetch');
      },
    });

    await expect(apiRequest('/tasks')).rejects.toMatchObject({ status: 0 });
  });

  it('returns undefined for 204 responses', async () => {
    mockApi({ 'DELETE /tasks/1': () => new Response(null, { status: 204 }) });
    await expect(apiRequest('/tasks/1', { method: 'DELETE' })).resolves.toBeUndefined();
  });
});

describe('refreshSession', () => {
  it('returns null when offline without clearing the session', async () => {
    setSession(session());
    mockApi({
      'POST /auth/refresh': () => {
        throw new TypeError('offline');
      },
    });

    await expect(refreshSession()).resolves.toBeNull();
    expect(hasAccessToken()).toBe(true);
  });
});

describe('buildQuery', () => {
  it('skips empty values and encodes the rest', () => {
    expect(buildQuery({ search: 'a&b', status: undefined, page: 2, empty: '' })).toBe('?search=a%26b&page=2');
    expect(buildQuery({})).toBe('');
  });
});

describe('authApi', () => {
  it('logout clears the local session even if the request fails', async () => {
    setSession(session());
    mockApi({
      'POST /auth/logout': () => {
        throw new TypeError('offline');
      },
    });

    await expect(authApi.logout()).rejects.toBeDefined();
    expect(hasAccessToken()).toBe(false);
  });

  it('change password signs the user out because the API revokes every session', async () => {
    setSession(session());
    mockApi({ 'POST /auth/change-password': () => new Response(null, { status: 204 }) });

    await authApi.changePassword('old password 1', 'new password 22');

    expect(hasAccessToken()).toBe(false);
  });
});
