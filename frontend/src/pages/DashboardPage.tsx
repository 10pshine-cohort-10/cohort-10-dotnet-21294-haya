import { Link } from 'react-router-dom';
import { tasksApi } from '../api/endpoints';
import type { Task, TaskStats, TaskStatus } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { DueLabel, PriorityBadge, StatusBadge } from '../components/Badges';
import { EmptyState, ErrorState, SkeletonRows } from '../components/Feedback';
import { IconPlus } from '../components/Icons';
import { PageHeader } from '../components/Layout';
import { useAsync } from '../lib/useAsync';

function greeting(now = new Date()): string {
  const hour = now.getHours();
  if (hour < 12) {
    return 'Good morning';
  }
  return hour < 18 ? 'Good afternoon' : 'Good evening';
}

const STAT_CARDS: { key: keyof Omit<TaskStats, 'total'>; status: TaskStatus; label: string; note: string }[] =
  [
    { key: 'pending', status: 'Pending', label: 'Pending', note: 'Not started yet' },
    { key: 'inProgress', status: 'InProgress', label: 'In progress', note: 'Being worked on' },
    { key: 'completed', status: 'Completed', label: 'Completed', note: 'Done and dusted' },
  ];

function StatsBoard({ stats }: { stats: TaskStats }) {
  const percent = stats.total === 0 ? 0 : Math.round((stats.completed / stats.total) * 100);
  return (
    <section aria-labelledby="stats-heading" className="stats">
      <h2 id="stats-heading" className="visually-hidden">
        Task counts
      </h2>
      <div className="stats__grid">
        {STAT_CARDS.map((card) => (
          <Link
            key={card.key}
            to={`/tasks?status=${card.status}`}
            className={`stat-card stat-card--${card.status.toLowerCase()}`}
          >
            <span className="stat-card__label">{card.label}</span>
            <span className="stat-card__value">{stats[card.key]}</span>
            <span className="stat-card__note">{card.note}</span>
          </Link>
        ))}
      </div>

      <div className="progress-card">
        <div className="progress-card__head">
          <span className="progress-card__title">Overall progress</span>
          <span className="progress-card__figure">
            <strong>{percent}%</strong> of {stats.total} {stats.total === 1 ? 'task' : 'tasks'} completed
          </span>
        </div>
        <div
          className="progress-bar"
          role="img"
          aria-label={`${stats.completed} completed, ${stats.inProgress} in progress, ${stats.pending} pending`}
        >
          {stats.total > 0 && (
            <>
              <span
                className="progress-bar__seg progress-bar__seg--completed"
                style={{ flexGrow: stats.completed }}
              />
              <span
                className="progress-bar__seg progress-bar__seg--inprogress"
                style={{ flexGrow: stats.inProgress }}
              />
              <span
                className="progress-bar__seg progress-bar__seg--pending"
                style={{ flexGrow: stats.pending }}
              />
            </>
          )}
        </div>
      </div>
    </section>
  );
}

function TaskMiniList({ tasks }: { tasks: Task[] }) {
  return (
    <ul className="mini-list">
      {tasks.map((task) => (
        <li key={task.id}>
          <Link to={`/tasks/${task.id}`} className="mini-list__item">
            <span className="mini-list__title">{task.title}</span>
            <span className="mini-list__meta">
              <StatusBadge status={task.status} />
              <PriorityBadge priority={task.priority} />
              <DueLabel dueDate={task.dueDate} status={task.status} />
            </span>
          </Link>
        </li>
      ))}
    </ul>
  );
}

export function DashboardPage() {
  const { user, isAdmin } = useAuth();
  const stats = useAsync((signal) => tasksApi.stats(signal), []);
  const upcoming = useAsync(
    (signal) => tasksApi.list({ sortBy: 'dueDate', sortDir: 'asc', pageSize: 30 }, signal),
    [],
  );
  const recent = useAsync(
    (signal) => tasksApi.list({ sortBy: 'createdAt', sortDir: 'desc', pageSize: 5 }, signal),
    [],
  );

  const upNext = (upcoming.data?.items ?? []).filter((t) => t.status !== 'Completed').slice(0, 5);
  const firstName = user?.fullName.split(' ')[0] ?? '';

  return (
    <>
      <PageHeader
        eyebrow={new Intl.DateTimeFormat(undefined, {
          weekday: 'long',
          day: 'numeric',
          month: 'long',
        }).format(new Date())}
        title={`${greeting()}, ${firstName}`}
        actions={
          <Link to="/tasks/new" className="btn btn--primary">
            <IconPlus width={18} height={18} /> New task
          </Link>
        }
      >
        <p className="page-subtitle">
          {isAdmin
            ? 'You are an administrator: these numbers cover every task in the workspace.'
            : 'Tasks you created and tasks assigned to you.'}
        </p>
      </PageHeader>

      {stats.error ? (
        <ErrorState error={stats.error} onRetry={stats.reload} />
      ) : stats.data ? (
        <StatsBoard stats={stats.data} />
      ) : (
        <div className="stats__grid" aria-busy="true">
          {STAT_CARDS.map((c) => (
            <div key={c.key} className="stat-card stat-card--loading">
              <span className="skeleton skeleton--short" />
              <span className="skeleton skeleton--number" />
            </div>
          ))}
        </div>
      )}

      <div className="dashboard__columns">
        <section className="panel" aria-labelledby="upnext-heading">
          <header className="panel__header">
            <h2 id="upnext-heading" className="panel__title">
              Up next
            </h2>
            <Link to="/tasks?sortBy=dueDate&sortDir=asc" className="link-arrow">
              All by due date
            </Link>
          </header>
          {upcoming.error ? (
            <ErrorState error={upcoming.error} onRetry={upcoming.reload} />
          ) : upcoming.loading ? (
            <SkeletonRows rows={4} />
          ) : upNext.length === 0 ? (
            <EmptyState title="Nothing waiting">
              <p>Open tasks with a due date show up here.</p>
            </EmptyState>
          ) : (
            <TaskMiniList tasks={upNext} />
          )}
        </section>

        <section className="panel" aria-labelledby="recent-heading">
          <header className="panel__header">
            <h2 id="recent-heading" className="panel__title">
              Recently added
            </h2>
            <Link to="/tasks?sortBy=createdAt&sortDir=desc" className="link-arrow">
              View all
            </Link>
          </header>
          {recent.error ? (
            <ErrorState error={recent.error} onRetry={recent.reload} />
          ) : recent.loading ? (
            <SkeletonRows rows={4} />
          ) : (recent.data?.items.length ?? 0) === 0 ? (
            <EmptyState title="No tasks yet">
              <p>
                <Link to="/tasks/new">Create your first task</Link> to get started.
              </p>
            </EmptyState>
          ) : (
            <TaskMiniList tasks={recent.data?.items ?? []} />
          )}
        </section>
      </div>
    </>
  );
}
