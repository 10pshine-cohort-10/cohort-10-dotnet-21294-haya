// Shapes of the JSON the API returns. Enums are sent as strings by the backend.

export const TASK_STATUSES = ['Pending', 'InProgress', 'Completed'] as const;
export type TaskStatus = (typeof TASK_STATUSES)[number];

export const TASK_PRIORITIES = ['Low', 'Medium', 'High'] as const;
export type TaskPriority = (typeof TASK_PRIORITIES)[number];

export const USER_ROLES = ['User', 'Admin'] as const;
export type UserRole = (typeof USER_ROLES)[number];

export interface UserProfile {
  id: string;
  fullName: string;
  email: string;
  userName: string;
  role: UserRole;
}

export interface AuthResponse {
  accessToken: string;
  tokenType: string;
  expiresAt: string;
  user: UserProfile;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface Reference {
  id: string;
}

export interface UserReference extends Reference {
  fullName: string;
}

export interface CategoryReference extends Reference {
  name: string;
}

export interface Task {
  id: string;
  title: string;
  description: string | null;
  status: TaskStatus;
  priority: TaskPriority;
  dueDate: string | null;
  category: CategoryReference | null;
  createdBy: UserReference;
  assignedTo: UserReference | null;
  createdAt: string;
  updatedAt: string | null;
  rowVersion: string;
}

export interface TaskStats {
  pending: number;
  inProgress: number;
  completed: number;
  total: number;
}

export interface TaskInput {
  title: string;
  description: string | null;
  status: TaskStatus;
  priority: TaskPriority;
  categoryId: string | null;
  dueDate: string | null;
  assignedToId: string | null;
}

export const TASK_SORT_FIELDS = ['createdAt', 'updatedAt', 'dueDate', 'priority', 'status', 'title'] as const;
export type TaskSortField = (typeof TASK_SORT_FIELDS)[number];
export type SortDirection = 'asc' | 'desc';

export interface TaskListQuery {
  search?: string;
  status?: TaskStatus;
  priority?: TaskPriority;
  categoryId?: string;
  assignedToId?: string;
  dueFrom?: string;
  dueTo?: string;
  sortBy?: TaskSortField;
  sortDir?: SortDirection;
  page?: number;
  pageSize?: number;
}

export interface Category {
  id: string;
  name: string;
}

export interface UserSummary {
  id: string;
  fullName: string;
  email: string;
  userName: string;
  role: UserRole;
  createdAt: string;
}
