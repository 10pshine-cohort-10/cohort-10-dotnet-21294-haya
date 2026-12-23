import type { CSSProperties } from 'react';
import type { TaskPriority, TaskStatus } from '../api/types';
import { PRIORITY_LABELS, STATUS_LABELS, dueState, initials, relativeDue } from '../lib/format';
import { IconCalendar } from './Icons';

export function StatusBadge({ status }: { status: TaskStatus }) {
  return (
    <span className={`status status--${status.toLowerCase()}`}>
      <span className="status__dot" aria-hidden="true" />
      {STATUS_LABELS[status]}
    </span>
  );
}

const PRIORITY_BARS: Record<TaskPriority, number> = { Low: 1, Medium: 2, High: 3 };

export function PriorityBadge({ priority }: { priority: TaskPriority }) {
  const bars = PRIORITY_BARS[priority];
  return (
    <span className={`priority priority--${priority.toLowerCase()}`}>
      <span className="priority__bars" aria-hidden="true">
        {[1, 2, 3].map((n) => (
          <span key={n} className={n <= bars ? 'is-on' : undefined} />
        ))}
      </span>
      {PRIORITY_LABELS[priority]}
      <span className="visually-hidden"> priority</span>
    </span>
  );
}

export function DueLabel({ dueDate, status }: { dueDate: string | null; status: TaskStatus }) {
  const state = dueState(dueDate, status);
  return (
    <span className={`due due--${state}`}>
      <IconCalendar width={15} height={15} />
      {relativeDue(dueDate, status)}
    </span>
  );
}

export function Avatar({ name, size = 'md' }: { name: string; size?: 'sm' | 'md' | 'lg' }) {
  // A stable hue per name keeps avatars recognisable without storing pictures.
  let hash = 0;
  for (const char of name) {
    hash = (hash * 31 + char.charCodeAt(0)) % 360;
  }
  return (
    <span
      className={`avatar avatar--${size}`}
      style={{ '--avatar-hue': hash } as CSSProperties}
      aria-hidden="true"
    >
      {initials(name)}
    </span>
  );
}
