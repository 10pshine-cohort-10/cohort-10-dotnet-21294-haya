import { apiRequest, buildQuery, setSession } from './client';
import type {
  AuthResponse,
  Category,
  PagedResult,
  Task,
  TaskInput,
  TaskListQuery,
  TaskStats,
  TaskStatus,
  UserProfile,
  UserRole,
  UserSummary,
} from './types';

export interface RegisterInput {
  fullName: string;
  email: string;
  userName: string;
  password: string;
}

export const authApi = {
  async login(userNameOrEmail: string, password: string): Promise<AuthResponse> {
    const session = await apiRequest<AuthResponse>('/auth/login', {
      method: 'POST',
      body: { userNameOrEmail, password },
      skipRefresh: true,
    });
    setSession(session);
    return session;
  },

  register(input: RegisterInput): Promise<UserProfile> {
    return apiRequest<UserProfile>('/auth/register', { method: 'POST', body: input, skipRefresh: true });
  },

  async logout(): Promise<void> {
    try {
      await apiRequest<undefined>('/auth/logout', { method: 'POST', csrf: true, skipRefresh: true });
    } finally {
      setSession(null);
    }
  },

  /** The API revokes every session after a password change, so the caller is signed out here too. */
  async changePassword(currentPassword: string, newPassword: string): Promise<void> {
    await apiRequest<undefined>('/auth/change-password', {
      method: 'POST',
      body: { currentPassword, newPassword },
    });
    setSession(null);
  },
};

export const tasksApi = {
  list: (query: TaskListQuery, signal?: AbortSignal) =>
    apiRequest<PagedResult<Task>>(`/tasks${buildQuery(query)}`, { signal }),
  get: (id: string, signal?: AbortSignal) => apiRequest<Task>(`/tasks/${encodeURIComponent(id)}`, { signal }),
  stats: (signal?: AbortSignal) => apiRequest<TaskStats>('/tasks/stats', { signal }),
  create: (input: TaskInput) => apiRequest<Task>('/tasks', { method: 'POST', body: input }),
  update: (id: string, input: TaskInput, rowVersion: string) =>
    apiRequest<Task>(`/tasks/${encodeURIComponent(id)}`, { method: 'PUT', body: { ...input, rowVersion } }),
  updateStatus: (id: string, status: TaskStatus, rowVersion: string) =>
    apiRequest<Task>(`/tasks/${encodeURIComponent(id)}/status`, {
      method: 'PATCH',
      body: { status, rowVersion },
    }),
  remove: (id: string) => apiRequest<undefined>(`/tasks/${encodeURIComponent(id)}`, { method: 'DELETE' }),
};

export const categoriesApi = {
  list: (signal?: AbortSignal) => apiRequest<Category[]>('/categories', { signal }),
  create: (name: string) => apiRequest<Category>('/categories', { method: 'POST', body: { name } }),
  update: (id: string, name: string) =>
    apiRequest<Category>(`/categories/${encodeURIComponent(id)}`, { method: 'PUT', body: { name } }),
  remove: (id: string) =>
    apiRequest<undefined>(`/categories/${encodeURIComponent(id)}`, { method: 'DELETE' }),
};

export const usersApi = {
  me: (signal?: AbortSignal) => apiRequest<UserProfile>('/users/me', { signal }),
  list: (query: { search?: string; page?: number; pageSize?: number }, signal?: AbortSignal) =>
    apiRequest<PagedResult<UserSummary>>(`/users${buildQuery(query)}`, { signal }),
  changeRole: (id: string, role: UserRole) =>
    apiRequest<undefined>(`/users/${encodeURIComponent(id)}/role`, { method: 'PATCH', body: { role } }),
};
