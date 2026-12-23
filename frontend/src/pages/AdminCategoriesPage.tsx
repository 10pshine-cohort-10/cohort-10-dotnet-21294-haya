import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { ApiError } from '../api/client';
import { categoriesApi } from '../api/endpoints';
import type { Category } from '../api/types';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { EmptyState, ErrorState, SkeletonRows } from '../components/Feedback';
import { IconEdit, IconPlus, IconTrash } from '../components/Icons';
import { PageHeader } from '../components/Layout';
import { useToast } from '../components/Toast';
import { errorMessage } from '../lib/errors';
import { useAsync } from '../lib/useAsync';
import { LIMITS, categorySchema, type CategoryForm } from '../lib/validation';

function conflictMessage(error: unknown, fallback: string): string {
  return error instanceof ApiError && error.isConflict ? error.message || fallback : errorMessage(error);
}

function CategoryNameForm({
  initial,
  submitLabel,
  onSubmit,
  onCancel,
}: {
  initial: string;
  submitLabel: string;
  onSubmit: (name: string) => Promise<string | null>;
  onCancel?: () => void;
}) {
  const {
    register,
    handleSubmit,
    reset,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<CategoryForm>({ resolver: zodResolver(categorySchema), defaultValues: { name: initial } });

  return (
    <form
      className="inline-form"
      noValidate
      onSubmit={handleSubmit(async ({ name }) => {
        const error = await onSubmit(name);
        if (error) {
          setError('name', { message: error });
        } else if (!onCancel) {
          reset({ name: '' });
        }
      })}
    >
      <label className="visually-hidden" htmlFor={`category-${submitLabel}-${initial}`}>
        Category name
      </label>
      <input
        id={`category-${submitLabel}-${initial}`}
        {...register('name')}
        className="input"
        placeholder="e.g. Research"
        maxLength={LIMITS.categoryName}
        aria-invalid={Boolean(errors.name)}
        autoFocus={Boolean(onCancel)}
        onKeyDown={(e) => {
          if (e.key === 'Escape' && onCancel) {
            onCancel();
          }
        }}
      />
      <button type="submit" className="btn btn--primary btn--sm" disabled={isSubmitting}>
        {isSubmitting ? 'Saving…' : submitLabel}
      </button>
      {onCancel && (
        <button type="button" className="btn btn--ghost btn--sm" onClick={onCancel}>
          Cancel
        </button>
      )}
      {errors.name?.message && (
        <p className="field__error inline-form__error" role="alert">
          {errors.name.message}
        </p>
      )}
    </form>
  );
}

export function AdminCategoriesPage() {
  const toast = useToast();
  const categories = useAsync((signal) => categoriesApi.list(signal), []);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [toDelete, setToDelete] = useState<Category | null>(null);
  const [deleting, setDeleting] = useState(false);

  async function create(name: string): Promise<string | null> {
    try {
      const created = await categoriesApi.create(name);
      toast.success(`Category “${created.name}” added.`);
      categories.reload();
      return null;
    } catch (error) {
      return conflictMessage(error, 'A category with this name already exists.');
    }
  }

  async function rename(id: string, name: string): Promise<string | null> {
    try {
      await categoriesApi.update(id, name);
      toast.success('Category renamed.');
      setEditingId(null);
      categories.reload();
      return null;
    } catch (error) {
      return conflictMessage(error, 'A category with this name already exists.');
    }
  }

  async function remove() {
    if (!toDelete) {
      return;
    }
    setDeleting(true);
    try {
      await categoriesApi.remove(toDelete.id);
      toast.success(`Category “${toDelete.name}” deleted.`);
      categories.reload();
    } catch (error) {
      toast.error(conflictMessage(error, 'This category is still used by tasks.'));
    } finally {
      setDeleting(false);
      setToDelete(null);
    }
  }

  return (
    <>
      <PageHeader eyebrow="Admin" title="Categories">
        <p className="page-subtitle">
          Everyone can pick these when creating a task. Only administrators can change them.
        </p>
      </PageHeader>

      <section className="panel" aria-labelledby="new-category-heading">
        <h2 id="new-category-heading" className="panel__title">
          <IconPlus width={18} height={18} /> Add a category
        </h2>
        <CategoryNameForm initial="" submitLabel="Add" onSubmit={create} />
      </section>

      <section className="panel panel--flush" aria-label="Categories">
        {categories.error ? (
          <ErrorState error={categories.error} onRetry={categories.reload} />
        ) : !categories.data ? (
          <SkeletonRows rows={4} />
        ) : categories.data.length === 0 ? (
          <EmptyState title="No categories yet" />
        ) : (
          <ul className="category-list">
            {categories.data.map((category) => (
              <li key={category.id} className="category-list__item">
                {editingId === category.id ? (
                  <CategoryNameForm
                    initial={category.name}
                    submitLabel="Save"
                    onSubmit={(name) => rename(category.id, name)}
                    onCancel={() => setEditingId(null)}
                  />
                ) : (
                  <>
                    <span className="chip chip--lg">{category.name}</span>
                    <span className="category-list__actions">
                      <button
                        type="button"
                        className="btn btn--icon"
                        onClick={() => setEditingId(category.id)}
                        aria-label={`Rename ${category.name}`}
                      >
                        <IconEdit width={18} height={18} />
                      </button>
                      <button
                        type="button"
                        className="btn btn--icon btn--icon-danger"
                        onClick={() => setToDelete(category)}
                        aria-label={`Delete ${category.name}`}
                      >
                        <IconTrash width={18} height={18} />
                      </button>
                    </span>
                  </>
                )}
              </li>
            ))}
          </ul>
        )}
      </section>

      <ConfirmDialog
        open={toDelete !== null}
        title="Delete this category?"
        confirmLabel="Delete category"
        tone="danger"
        busy={deleting}
        onConfirm={remove}
        onCancel={() => setToDelete(null)}
      >
        <p>
          <strong>{toDelete?.name}</strong> can only be deleted when no task uses it. Move those tasks to
          another category first.
        </p>
      </ConfirmDialog>
    </>
  );
}
