import { useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { categoriesApi, tasksApi, usersApi } from '../api/endpoints';
import {
  TASK_PRIORITIES,
  TASK_SORT_FIELDS,
  TASK_STATUSES,
  type SortDirection,
  type TaskListQuery,
  type TaskPriority,
  type TaskSortField,
  type TaskStatus,
} from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { Avatar, DueLabel, PriorityBadge, StatusBadge } from '../components/Badges';
import { EmptyState, ErrorState, SkeletonRows } from '../components/Feedback';
import { IconPlus, IconSearch } from '../components/Icons';
import { PageHeader } from '../components/Layout';
import { Pagination } from '../components/Pagination';
import { PRIORITY_LABELS, STATUS_LABELS, formatDate, fromDateInputValue } from '../lib/format';
import { useAsync, useDebouncedValue } from '../lib/useAsync';
import { LIMITS } from '../lib/validation';

const PAGE_SIZE = 10;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const DATE = /^\d{4}-\d{2}-\d{2}$/;

const SORT_LABELS: Record<TaskSortField, string> = {
  createdAt: 'Created',
  updatedAt: 'Last updated',
  dueDate: 'Due date',
  priority: 'Priority',
  status: 'Status',
  title: 'Title',
};

function pick<T extends string>(value: string | null, allowed: readonly T[]): T | undefined {
  return allowed.find((item) => item === value);
}

/** Reads the filters from the URL. Unknown values are dropped, so a hand-edited URL cannot break the page. */
function readQuery(params: URLSearchParams): TaskListQuery & { dueFromDay?: string; dueToDay?: string } {
  const page = Number.parseInt(params.get('page') ?? '1', 10);
  const categoryId = params.get('categoryId') ?? '';
  const assignedToId = params.get('assignedToId') ?? '';
  const dueFromDay = params.get('dueFrom') ?? '';
  const dueToDay = params.get('dueTo') ?? '';
  return {
    search: (params.get('search') ?? '').slice(0, LIMITS.search) || undefined,
    status: pick<TaskStatus>(params.get('status'), TASK_STATUSES),
    priority: pick<TaskPriority>(params.get('priority'), TASK_PRIORITIES),
    categoryId: GUID.test(categoryId) ? categoryId : undefined,
    assignedToId: GUID.test(assignedToId) ? assignedToId : undefined,
    dueFromDay: DATE.test(dueFromDay) ? dueFromDay : undefined,
    dueToDay: DATE.test(dueToDay) ? dueToDay : undefined,
    sortBy: pick<TaskSortField>(params.get('sortBy'), TASK_SORT_FIELDS) ?? 'createdAt',
    sortDir: pick<SortDirection>(params.get('sortDir'), ['asc', 'desc']) ?? 'desc',
    page: Number.isFinite(page) && page >= 1 && page <= 10000 ? page : 1,
  };
}

/** Start of the picked day (local time), as the lower bound of a due-date range. */
function startOfDayIso(day: string): string | undefined {
  const [y, m, d] = day.split('-').map(Number) as [number, number, number];
  const date = new Date(y, m - 1, d, 0, 0, 0, 0);
  return Number.isNaN(date.getTime()) ? undefined : date.toISOString();
}

export function TasksPage() {
  const { isAdmin } = useAuth();
  const [params, setParams] = useSearchParams();
  const query = readQuery(params);
  const [searchText, setSearchText] = useState(query.search ?? '');
  const debouncedSearch = useDebouncedValue(searchText.trim(), 350);

  const categories = useAsync((signal) => categoriesApi.list(signal), []);
  const users = useAsync(
    (signal) => (isAdmin ? usersApi.list({ pageSize: 100 }, signal) : Promise.resolve(undefined)),
    [isAdmin],
  );

  function update(changes: Record<string, string | undefined>, resetPage = true) {
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        for (const [key, value] of Object.entries(changes)) {
          if (value) {
            next.set(key, value);
          } else {
            next.delete(key);
          }
        }
        if (resetPage) {
          next.delete('page');
        }
        return next;
      },
      { replace: true },
    );
  }

  // Push the debounced search text into the URL.
  useEffect(() => {
    if ((query.search ?? '') !== debouncedSearch) {
      update({ search: debouncedSearch || undefined });
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps -- only react to the debounced text
  }, [debouncedSearch]);

  const apiQuery: TaskListQuery = {
    search: query.search,
    status: query.status,
    priority: query.priority,
    categoryId: query.categoryId,
    assignedToId: query.assignedToId,
    dueFrom: query.dueFromDay ? startOfDayIso(query.dueFromDay) : undefined,
    dueTo: query.dueToDay ? (fromDateInputValue(query.dueToDay) ?? undefined) : undefined,
    sortBy: query.sortBy,
    sortDir: query.sortDir,
    page: query.page,
    pageSize: PAGE_SIZE,
  };
  const queryKey = JSON.stringify(apiQuery);
  const tasks = useAsync((signal) => tasksApi.list(apiQuery, signal), [queryKey]);

  const activeFilters = [
    query.search,
    query.status,
    query.priority,
    query.categoryId,
    query.assignedToId,
    query.dueFromDay,
    query.dueToDay,
  ].filter(Boolean).length;

  function clearFilters() {
    setSearchText('');
    setParams(new URLSearchParams(), { replace: true });
  }

  const result = tasks.data;

  return (
    <>
      <PageHeader
        eyebrow={isAdmin ? 'All tasks' : 'Your tasks'}
        title="Tasks"
        actions={
          <Link to="/tasks/new" className="btn btn--primary">
            <IconPlus width={18} height={18} /> New task
          </Link>
        }
      />

      <section className="filters" aria-label="Filters">
        <div className="filters__search">
          <IconSearch className="filters__search-icon" />
          <label htmlFor="task-search" className="visually-hidden">
            Search tasks
          </label>
          <input
            id="task-search"
            type="search"
            className="input"
            placeholder="Search title or description…"
            value={searchText}
            maxLength={LIMITS.search}
            onChange={(e) => setSearchText(e.target.value)}
          />
        </div>

        <div className="filters__grid">
          <label className="filter">
            <span className="filter__label">Status</span>
            <select
              className="input"
              value={query.status ?? ''}
              onChange={(e) => update({ status: e.target.value || undefined })}
            >
              <option value="">Any</option>
              {TASK_STATUSES.map((s) => (
                <option key={s} value={s}>
                  {STATUS_LABELS[s]}
                </option>
              ))}
            </select>
          </label>
          <label className="filter">
            <span className="filter__label">Priority</span>
            <select
              className="input"
              value={query.priority ?? ''}
              onChange={(e) => update({ priority: e.target.value || undefined })}
            >
              <option value="">Any</option>
              {TASK_PRIORITIES.map((p) => (
                <option key={p} value={p}>
                  {PRIORITY_LABELS[p]}
                </option>
              ))}
            </select>
          </label>
          <label className="filter">
            <span className="filter__label">Category</span>
            <select
              className="input"
              value={query.categoryId ?? ''}
              onChange={(e) => update({ categoryId: e.target.value || undefined })}
            >
              <option value="">Any</option>
              {(categories.data ?? []).map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </select>
          </label>
          {isAdmin && (
            <label className="filter">
              <span className="filter__label">Assignee</span>
              <select
                className="input"
                value={query.assignedToId ?? ''}
                onChange={(e) => update({ assignedToId: e.target.value || undefined })}
              >
                <option value="">Anyone</option>
                {(users.data?.items ?? []).map((u) => (
                  <option key={u.id} value={u.id}>
                    {u.fullName}
                  </option>
                ))}
              </select>
            </label>
          )}
          <label className="filter">
            <span className="filter__label">Due from</span>
            <input
              type="date"
              className="input"
              value={query.dueFromDay ?? ''}
              min="2000-01-01"
              max="2100-12-31"
              onChange={(e) => update({ dueFrom: e.target.value || undefined })}
            />
          </label>
          <label className="filter">
            <span className="filter__label">Due to</span>
            <input
              type="date"
              className="input"
              value={query.dueToDay ?? ''}
              min="2000-01-01"
              max="2100-12-31"
              onChange={(e) => update({ dueTo: e.target.value || undefined })}
            />
          </label>
          <label className="filter">
            <span className="filter__label">Sort by</span>
            <select
              className="input"
              value={query.sortBy}
              onChange={(e) => update({ sortBy: e.target.value }, false)}
            >
              {TASK_SORT_FIELDS.map((f) => (
                <option key={f} value={f}>
                  {SORT_LABELS[f]}
                </option>
              ))}
            </select>
          </label>
          <div className="filter">
            <span className="filter__label" id="sort-dir-label">
              Order
            </span>
            <div className="segmented" role="group" aria-labelledby="sort-dir-label">
              {(['asc', 'desc'] as const).map((dir) => (
                <button
                  key={dir}
                  type="button"
                  className="segmented__option"
                  aria-pressed={query.sortDir === dir}
                  onClick={() => update({ sortDir: dir }, false)}
                >
                  {dir === 'asc' ? 'Ascending' : 'Descending'}
                </button>
              ))}
            </div>
          </div>
        </div>

        {activeFilters > 0 && (
          <div className="filters__active">
            <span>
              {activeFilters} {activeFilters === 1 ? 'filter' : 'filters'} active
            </span>
            <button type="button" className="btn btn--link" onClick={clearFilters}>
              Clear all
            </button>
          </div>
        )}
      </section>

      <section className="panel panel--flush" aria-label="Task list" aria-busy={tasks.loading}>
        {tasks.error ? (
          <ErrorState error={tasks.error} onRetry={tasks.reload} />
        ) : tasks.loading && !result ? (
          <SkeletonRows rows={6} />
        ) : !result || result.items.length === 0 ? (
          <EmptyState title={activeFilters > 0 ? 'No tasks match these filters' : 'No tasks yet'}>
            {activeFilters > 0 ? (
              <button type="button" className="btn btn--ghost" onClick={clearFilters}>
                Clear filters
              </button>
            ) : (
              <Link to="/tasks/new" className="btn btn--primary">
                <IconPlus width={18} height={18} /> Create a task
              </Link>
            )}
          </EmptyState>
        ) : (
          <>
            <table className={`task-table${tasks.loading ? ' is-refreshing' : ''}`}>
              <thead>
                <tr>
                  <th scope="col">Task</th>
                  <th scope="col">Status</th>
                  <th scope="col">Priority</th>
                  <th scope="col">Due</th>
                  <th scope="col">Assignee</th>
                </tr>
              </thead>
              <tbody>
                {result.items.map((task) => (
                  <tr key={task.id}>
                    <td data-label="Task">
                      <Link to={`/tasks/${task.id}`} className="task-table__title">
                        {task.title}
                      </Link>
                      <span className="task-table__sub">
                        {task.category ? <span className="chip">{task.category.name}</span> : null}
                        <span>Created {formatDate(task.createdAt)}</span>
                      </span>
                    </td>
                    <td data-label="Status">
                      <StatusBadge status={task.status} />
                    </td>
                    <td data-label="Priority">
                      <PriorityBadge priority={task.priority} />
                    </td>
                    <td data-label="Due">
                      <DueLabel dueDate={task.dueDate} status={task.status} />
                    </td>
                    <td data-label="Assignee">
                      {task.assignedTo ? (
                        <span className="person">
                          <Avatar name={task.assignedTo.fullName} size="sm" />
                          {task.assignedTo.fullName}
                        </span>
                      ) : (
                        <span className="muted">Unassigned</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            <Pagination
              page={result.page}
              totalPages={result.totalPages}
              totalCount={result.totalCount}
              pageSize={result.pageSize}
              onPageChange={(page) => update({ page: page > 1 ? String(page) : undefined }, false)}
            />
          </>
        )}
      </section>
    </>
  );
}
