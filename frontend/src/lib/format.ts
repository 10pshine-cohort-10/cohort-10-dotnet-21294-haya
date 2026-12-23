import type { TaskPriority, TaskStatus } from '../api/types';

export const STATUS_LABELS: Record<TaskStatus, string> = {
  Pending: 'Pending',
  InProgress: 'In progress',
  Completed: 'Completed',
};

export const PRIORITY_LABELS: Record<TaskPriority, string> = {
  Low: 'Low',
  Medium: 'Medium',
  High: 'High',
};

const dateFormatter = new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
const dateTimeFormatter = new Intl.DateTimeFormat(undefined, {
  day: 'numeric',
  month: 'short',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
});

export function formatDate(value: string | null | undefined): string {
  if (!value) {
    return '—';
  }
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? '—' : dateFormatter.format(date);
}

export function formatDateTime(value: string | null | undefined): string {
  if (!value) {
    return '—';
  }
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? '—' : dateTimeFormatter.format(date);
}

const DAY_MS = 24 * 60 * 60 * 1000;

function startOfDay(date: Date): number {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();
}

export type DueState = 'none' | 'overdue' | 'today' | 'soon' | 'later' | 'done';

/** How urgent a due date is, relative to `now` (local calendar days). Completed tasks are never overdue. */
export function dueState(dueDate: string | null, status: TaskStatus, now: Date = new Date()): DueState {
  if (!dueDate) {
    return 'none';
  }
  if (status === 'Completed') {
    return 'done';
  }
  const days = Math.round((startOfDay(new Date(dueDate)) - startOfDay(now)) / DAY_MS);
  if (days < 0) {
    return 'overdue';
  }
  if (days === 0) {
    return 'today';
  }
  return days <= 3 ? 'soon' : 'later';
}

export function relativeDue(dueDate: string | null, status: TaskStatus, now: Date = new Date()): string {
  const state = dueState(dueDate, status, now);
  if (state === 'none' || !dueDate) {
    return 'No due date';
  }
  const days = Math.round((startOfDay(new Date(dueDate)) - startOfDay(now)) / DAY_MS);
  if (state === 'done') {
    return `Due ${formatDate(dueDate)}`;
  }
  if (days === 0) {
    return 'Due today';
  }
  if (days === 1) {
    return 'Due tomorrow';
  }
  if (days === -1) {
    return 'Overdue by 1 day';
  }
  return days < 0 ? `Overdue by ${-days} days` : `Due in ${days} days`;
}

/** `<input type="date">` value (yyyy-mm-dd, local) from an ISO date-time. */
export function toDateInputValue(value: string | null | undefined): string {
  if (!value) {
    return '';
  }
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) {
    return '';
  }
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${date.getFullYear()}-${month}-${day}`;
}

/**
 * ISO date-time for a picked calendar day. End of the local day, so a task due "today" is not overdue
 * until the day is over, and the API receives the user's offset.
 */
export function fromDateInputValue(value: string): string | null {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) {
    return null;
  }
  const [year, month, day] = value.split('-').map(Number) as [number, number, number];
  const date = new Date(year, month - 1, day, 23, 59, 0, 0);
  return Number.isNaN(date.getTime()) ? null : date.toISOString();
}

export function initials(fullName: string): string {
  const parts = fullName.trim().split(/\s+/).filter(Boolean);
  const first = parts[0]?.charAt(0) ?? '';
  const last = parts.length > 1 ? (parts[parts.length - 1]?.charAt(0) ?? '') : '';
  return (first + last).toUpperCase() || '?';
}
