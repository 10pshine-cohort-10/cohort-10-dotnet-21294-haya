import { zodResolver } from '@hookform/resolvers/zod';
import { useEffect, useState } from 'react';
import { useForm, useWatch } from 'react-hook-form';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ApiError } from '../api/client';
import { categoriesApi, tasksApi, usersApi } from '../api/endpoints';
import {
  TASK_PRIORITIES,
  TASK_STATUSES,
  type Category,
  type Task,
  type TaskInput,
  type UserSummary,
} from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { Field } from '../components/Field';
import { EmptyState, ErrorState, FormAlert, SkeletonRows } from '../components/Feedback';
import { IconArrowLeft } from '../components/Icons';
import { PageHeader } from '../components/Layout';
import { useToast } from '../components/Toast';
import { errorMessage } from '../lib/errors';
import { PRIORITY_LABELS, STATUS_LABELS, fromDateInputValue, toDateInputValue } from '../lib/format';
import { taskPermissions } from '../lib/permissions';
import { useAsync } from '../lib/useAsync';
import { LIMITS, taskSchema, type TaskForm } from '../lib/validation';

const EMPTY_FORM: TaskForm = {
  title: '',
  description: '',
  status: 'Pending',
  priority: 'Medium',
  categoryId: '',
  dueDate: '',
  assignedToId: '',
};

function toForm(task: Task): TaskForm {
  return {
    title: task.title,
    description: task.description ?? '',
    status: task.status,
    priority: task.priority,
    categoryId: task.category?.id ?? '',
    dueDate: toDateInputValue(task.dueDate),
    assignedToId: task.assignedTo?.id ?? '',
  };
}

const API_FIELDS = [
  'title',
  'description',
  'status',
  'priority',
  'categoryId',
  'dueDate',
  'assignedToId',
] as const;

export function TaskFormPage() {
  const { id } = useParams();
  const isEdit = Boolean(id);
  const { isAdmin } = useAuth();
  const existing = useAsync((signal) => (id ? tasksApi.get(id, signal) : Promise.resolve(undefined)), [id]);
  // The selects must have their options before the form mounts; otherwise the browser cannot select the
  // saved category/assignee and saving would silently clear them.
  const categories = useAsync((signal) => categoriesApi.list(signal), []);
  const users = useAsync(
    (signal) => (isAdmin ? usersApi.list({ pageSize: 100 }, signal) : Promise.resolve(undefined)),
    [isAdmin],
  );

  if (isEdit && existing.error) {
    if (existing.error instanceof ApiError && (existing.error.isNotFound || existing.error.status === 400)) {
      return (
        <EmptyState title="Task not found">
          <Link to="/tasks" className="btn btn--ghost">
            Back to tasks
          </Link>
        </EmptyState>
      );
    }
    return <ErrorState error={existing.error} onRetry={existing.reload} />;
  }
  if (categories.error) {
    return <ErrorState error={categories.error} onRetry={categories.reload} />;
  }
  if ((isEdit && !existing.data) || categories.loading || users.loading) {
    return <SkeletonRows rows={6} />;
  }
  return (
    <TaskFormView
      key={existing.data?.rowVersion ?? 'new'}
      task={existing.data}
      categories={categories.data ?? []}
      users={users.data?.items ?? []}
      usersFailed={Boolean(users.error)}
    />
  );
}

interface TaskFormViewProps {
  task: Task | undefined;
  categories: Category[];
  users: UserSummary[];
  usersFailed: boolean;
}

function TaskFormView({ task, categories, users, usersFailed }: TaskFormViewProps) {
  const { user, isAdmin } = useAuth();
  const navigate = useNavigate();
  const toast = useToast();
  const [formError, setFormError] = useState<string | null>(null);
  const {
    register,
    handleSubmit,
    setError,
    control,
    formState: { errors, isSubmitting, isDirty },
  } = useForm<TaskForm>({
    resolver: zodResolver(taskSchema),
    defaultValues: task ? toForm(task) : EMPTY_FORM,
  });

  const descriptionLength = useWatch({ control, name: 'description' }).length;

  // Warn before closing the tab with unsaved changes.
  useEffect(() => {
    if (!isDirty) {
      return;
    }
    const handler = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener('beforeunload', handler);
    return () => window.removeEventListener('beforeunload', handler);
  }, [isDirty]);

  if (task && !taskPermissions(task, user?.id, isAdmin).canEdit) {
    return (
      <EmptyState title="You cannot edit this task">
        <p>
          Only the person who created it or an administrator can edit it. You can still change its status.
        </p>
        <Link to={`/tasks/${task.id}`} className="btn btn--ghost">
          Back to task
        </Link>
      </EmptyState>
    );
  }

  async function onSubmit(values: TaskForm) {
    setFormError(null);
    const input: TaskInput = {
      title: values.title,
      description: values.description.trim() === '' ? null : values.description,
      status: values.status,
      priority: values.priority,
      categoryId: values.categoryId || null,
      dueDate: values.dueDate ? fromDateInputValue(values.dueDate) : null,
      // Only admins choose an assignee; for others the current assignee is kept unchanged.
      assignedToId: isAdmin ? values.assignedToId || null : (task?.assignedTo?.id ?? null),
    };

    try {
      const saved = task
        ? await tasksApi.update(task.id, input, task.rowVersion)
        : await tasksApi.create(input);
      toast.success(task ? 'Changes saved.' : 'Task created.');
      navigate(`/tasks/${saved.id}`, { replace: true });
    } catch (error) {
      if (error instanceof ApiError && error.status === 400) {
        let mapped = false;
        for (const field of API_FIELDS) {
          const message = error.fieldErrors[field]?.[0];
          if (message) {
            setError(field, { message });
            mapped = true;
          }
        }
        if (mapped) {
          return;
        }
      }
      setFormError(
        error instanceof ApiError && error.isConflict
          ? 'Someone else saved this task while you were editing. Reload the page to see their changes, then edit again.'
          : errorMessage(error),
      );
    }
  }

  const backTo = task ? `/tasks/${task.id}` : '/tasks';

  return (
    <>
      <Link to={backTo} className="back-link">
        <IconArrowLeft width={18} height={18} /> {task ? 'Back to task' : 'All tasks'}
      </Link>
      <PageHeader eyebrow={task ? 'Edit task' : 'New task'} title={task ? task.title : 'Create a task'} />

      <form className="panel form form--task" onSubmit={handleSubmit(onSubmit)} noValidate>
        <FormAlert message={formError} />

        <Field label="Title" error={errors.title?.message}>
          {(a11y) => (
            <input
              {...a11y}
              {...register('title')}
              className="input input--lg"
              placeholder="What needs to be done?"
              maxLength={LIMITS.taskTitle}
              autoFocus={!task}
            />
          )}
        </Field>

        <Field
          label="Description"
          error={errors.description?.message}
          hint={`${descriptionLength} / ${LIMITS.taskDescription}`}
        >
          {(a11y) => (
            <textarea
              {...a11y}
              {...register('description')}
              className="input textarea"
              rows={6}
              placeholder="Add details, links or acceptance criteria (optional)"
              maxLength={LIMITS.taskDescription}
            />
          )}
        </Field>

        <div className="form__grid">
          <Field label="Status" error={errors.status?.message}>
            {(a11y) => (
              <select {...a11y} {...register('status')} className="input">
                {TASK_STATUSES.map((s) => (
                  <option key={s} value={s}>
                    {STATUS_LABELS[s]}
                  </option>
                ))}
              </select>
            )}
          </Field>
          <Field label="Priority" error={errors.priority?.message}>
            {(a11y) => (
              <select {...a11y} {...register('priority')} className="input">
                {TASK_PRIORITIES.map((p) => (
                  <option key={p} value={p}>
                    {PRIORITY_LABELS[p]}
                  </option>
                ))}
              </select>
            )}
          </Field>
          <Field label="Category" error={errors.categoryId?.message}>
            {(a11y) => (
              <select {...a11y} {...register('categoryId')} className="input">
                <option value="">No category</option>
                {categories.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.name}
                  </option>
                ))}
              </select>
            )}
          </Field>
          <Field label="Due date" error={errors.dueDate?.message}>
            {(a11y) => (
              <input
                {...a11y}
                {...register('dueDate')}
                type="date"
                className="input"
                min="2000-01-01"
                max="2100-12-31"
              />
            )}
          </Field>
          {isAdmin && (
            <Field
              label="Assign to"
              error={errors.assignedToId?.message}
              hint={usersFailed ? 'Could not load users.' : 'Only administrators can assign tasks.'}
            >
              {(a11y) => (
                <select {...a11y} {...register('assignedToId')} className="input">
                  <option value="">Unassigned</option>
                  {users.map((u) => (
                    <option key={u.id} value={u.id}>
                      {u.fullName} (@{u.userName})
                    </option>
                  ))}
                  {/* Keep the current assignee selectable even if they are not on the first page of users. */}
                  {task?.assignedTo && !users.some((u) => u.id === task.assignedTo?.id) && (
                    <option value={task.assignedTo.id}>{task.assignedTo.fullName}</option>
                  )}
                </select>
              )}
            </Field>
          )}
        </div>

        <div className="form__actions">
          <Link to={backTo} className="btn btn--ghost">
            Cancel
          </Link>
          <button type="submit" className="btn btn--primary" disabled={isSubmitting}>
            {isSubmitting ? 'Saving…' : task ? 'Save changes' : 'Create task'}
          </button>
        </div>
      </form>
    </>
  );
}
