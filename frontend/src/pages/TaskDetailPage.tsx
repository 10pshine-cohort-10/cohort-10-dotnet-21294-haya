import { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ApiError } from '../api/client';
import { tasksApi } from '../api/endpoints';
import { TASK_STATUSES, type TaskStatus } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { Avatar, DueLabel, PriorityBadge, StatusBadge } from '../components/Badges';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { EmptyState, ErrorState, SkeletonRows } from '../components/Feedback';
import { IconArrowLeft, IconEdit, IconTrash } from '../components/Icons';
import { PageHeader } from '../components/Layout';
import { useToast } from '../components/Toast';
import { errorMessage } from '../lib/errors';
import { STATUS_LABELS, formatDate, formatDateTime } from '../lib/format';
import { taskPermissions } from '../lib/permissions';
import { useAsync } from '../lib/useAsync';

export function TaskDetailPage() {
  const { id = '' } = useParams();
  const { user, isAdmin } = useAuth();
  const navigate = useNavigate();
  const toast = useToast();
  const task = useAsync((signal) => tasksApi.get(id, signal), [id]);
  const [savingStatus, setSavingStatus] = useState<TaskStatus | null>(null);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [deleting, setDeleting] = useState(false);

  if (task.error) {
    if (task.error instanceof ApiError && (task.error.isNotFound || task.error.status === 400)) {
      return (
        <EmptyState title="Task not found">
          <p>It may have been deleted, or it is not shared with you.</p>
          <Link to="/tasks" className="btn btn--ghost">
            Back to tasks
          </Link>
        </EmptyState>
      );
    }
    return <ErrorState error={task.error} onRetry={task.reload} />;
  }
  if (!task.data) {
    return <SkeletonRows rows={6} />;
  }

  const current = task.data;
  const permissions = taskPermissions(current, user?.id, isAdmin);

  async function changeStatus(status: TaskStatus) {
    if (status === current.status) {
      return;
    }
    setSavingStatus(status);
    try {
      const updated = await tasksApi.updateStatus(current.id, status, current.rowVersion);
      task.setData(updated);
      toast.success(`Marked as ${STATUS_LABELS[status].toLowerCase()}.`);
    } catch (error) {
      toast.error(errorMessage(error));
      if (error instanceof ApiError && error.isConflict) {
        task.reload();
      }
    } finally {
      setSavingStatus(null);
    }
  }

  async function handleDelete() {
    setDeleting(true);
    try {
      await tasksApi.remove(current.id);
      toast.success('Task deleted.');
      navigate('/tasks', { replace: true });
    } catch (error) {
      toast.error(errorMessage(error));
      setDeleting(false);
      setConfirmDelete(false);
    }
  }

  return (
    <>
      <Link to="/tasks" className="back-link">
        <IconArrowLeft width={18} height={18} /> All tasks
      </Link>

      <PageHeader
        title={current.title}
        actions={
          (permissions.canEdit || permissions.canDelete) && (
            <>
              {permissions.canEdit && (
                <Link to={`/tasks/${current.id}/edit`} className="btn btn--ghost">
                  <IconEdit width={18} height={18} /> Edit
                </Link>
              )}
              {permissions.canDelete && (
                <button
                  type="button"
                  className="btn btn--danger-ghost"
                  onClick={() => setConfirmDelete(true)}
                >
                  <IconTrash width={18} height={18} /> Delete
                </button>
              )}
            </>
          )
        }
      >
        <div className="detail-badges">
          <StatusBadge status={current.status} />
          <PriorityBadge priority={current.priority} />
          <DueLabel dueDate={current.dueDate} status={current.status} />
        </div>
      </PageHeader>

      <div className="detail">
        <section className="panel detail__main" aria-labelledby="description-heading">
          <h2 id="description-heading" className="panel__title">
            Description
          </h2>
          {current.description ? (
            // Rendered as text (React escapes it), line breaks kept by CSS. Never as HTML.
            <p className="detail__description">{current.description}</p>
          ) : (
            <p className="muted">No description.</p>
          )}

          {permissions.canChangeStatus && (
            <div className="status-switch">
              <h3 className="status-switch__title" id="status-switch-label">
                Update status
              </h3>
              <div className="segmented segmented--status" role="group" aria-labelledby="status-switch-label">
                {TASK_STATUSES.map((status) => (
                  <button
                    key={status}
                    type="button"
                    className={`segmented__option segmented__option--${status.toLowerCase()}`}
                    aria-pressed={current.status === status}
                    disabled={savingStatus !== null}
                    onClick={() => changeStatus(status)}
                  >
                    {savingStatus === status ? 'Saving…' : STATUS_LABELS[status]}
                  </button>
                ))}
              </div>
            </div>
          )}
        </section>

        <aside className="panel detail__meta" aria-label="Details">
          <dl className="meta-list">
            <div>
              <dt>Category</dt>
              <dd>{current.category ? <span className="chip">{current.category.name}</span> : '—'}</dd>
            </div>
            <div>
              <dt>Due date</dt>
              <dd>{formatDate(current.dueDate)}</dd>
            </div>
            <div>
              <dt>Assigned to</dt>
              <dd>
                {current.assignedTo ? (
                  <span className="person">
                    <Avatar name={current.assignedTo.fullName} size="sm" />
                    {current.assignedTo.fullName}
                  </span>
                ) : (
                  'Unassigned'
                )}
              </dd>
            </div>
            <div>
              <dt>Created by</dt>
              <dd>
                <span className="person">
                  <Avatar name={current.createdBy.fullName} size="sm" />
                  {current.createdBy.fullName}
                </span>
              </dd>
            </div>
            <div>
              <dt>Created</dt>
              <dd>{formatDateTime(current.createdAt)}</dd>
            </div>
            <div>
              <dt>Last updated</dt>
              <dd>{formatDateTime(current.updatedAt)}</dd>
            </div>
          </dl>
        </aside>
      </div>

      <ConfirmDialog
        open={confirmDelete}
        title="Delete this task?"
        confirmLabel="Delete task"
        tone="danger"
        busy={deleting}
        onConfirm={handleDelete}
        onCancel={() => setConfirmDelete(false)}
      >
        <p>
          <strong>{current.title}</strong> will disappear from every list and from the dashboard counts.
        </p>
      </ConfirmDialog>
    </>
  );
}
