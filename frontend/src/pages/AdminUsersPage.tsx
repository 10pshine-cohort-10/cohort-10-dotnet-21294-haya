import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { usersApi } from '../api/endpoints';
import type { UserRole, UserSummary } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { Avatar } from '../components/Badges';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { EmptyState, ErrorState, SkeletonRows } from '../components/Feedback';
import { IconSearch, IconShield } from '../components/Icons';
import { PageHeader } from '../components/Layout';
import { Pagination } from '../components/Pagination';
import { useToast } from '../components/Toast';
import { errorMessage } from '../lib/errors';
import { formatDate } from '../lib/format';
import { useAsync, useDebouncedValue } from '../lib/useAsync';
import { LIMITS } from '../lib/validation';

const PAGE_SIZE = 10;

export function AdminUsersPage() {
  const { user: me } = useAuth();
  const toast = useToast();
  const [params, setParams] = useSearchParams();
  const pageParam = Number.parseInt(params.get('page') ?? '1', 10);
  const page = Number.isFinite(pageParam) && pageParam >= 1 && pageParam <= 10000 ? pageParam : 1;
  const [searchText, setSearchText] = useState(params.get('search') ?? '');
  const search = useDebouncedValue(searchText.trim(), 350);
  const [pending, setPending] = useState<{ user: UserSummary; role: UserRole } | null>(null);
  const [saving, setSaving] = useState(false);

  const users = useAsync(
    (signal) => usersApi.list({ search: search || undefined, page, pageSize: PAGE_SIZE }, signal),
    [search, page],
  );

  function goToPage(next: number) {
    setParams(
      (current) => {
        const copy = new URLSearchParams(current);
        if (next > 1) {
          copy.set('page', String(next));
        } else {
          copy.delete('page');
        }
        return copy;
      },
      { replace: true },
    );
  }

  function onSearchChange(value: string) {
    setSearchText(value);
    setParams(value.trim() ? { search: value.trim() } : {}, { replace: true });
  }

  async function confirmRoleChange() {
    if (!pending) {
      return;
    }
    setSaving(true);
    try {
      await usersApi.changeRole(pending.user.id, pending.role);
      toast.success(
        pending.role === 'Admin'
          ? `${pending.user.fullName} is now an administrator.`
          : `${pending.user.fullName} is now a member.`,
      );
      users.reload();
    } catch (error) {
      toast.error(errorMessage(error));
    } finally {
      setSaving(false);
      setPending(null);
    }
  }

  const result = users.data;

  return (
    <>
      <PageHeader eyebrow="Admin" title="Users">
        <p className="page-subtitle">
          Promote members to administrators or move administrators back to members.
        </p>
      </PageHeader>

      <div className="filters filters--compact">
        <div className="filters__search">
          <IconSearch className="filters__search-icon" />
          <label htmlFor="user-search" className="visually-hidden">
            Search users
          </label>
          <input
            id="user-search"
            type="search"
            className="input"
            placeholder="Search name, e-mail or user name…"
            maxLength={LIMITS.search}
            value={searchText}
            onChange={(e) => onSearchChange(e.target.value)}
          />
        </div>
      </div>

      <section className="panel panel--flush" aria-label="Users" aria-busy={users.loading}>
        {users.error ? (
          <ErrorState error={users.error} onRetry={users.reload} />
        ) : users.loading && !result ? (
          <SkeletonRows rows={6} />
        ) : !result || result.items.length === 0 ? (
          <EmptyState title="No users found" />
        ) : (
          <>
            <table className="task-table user-table">
              <thead>
                <tr>
                  <th scope="col">User</th>
                  <th scope="col">E-mail</th>
                  <th scope="col">Joined</th>
                  <th scope="col">Role</th>
                  <th scope="col">
                    <span className="visually-hidden">Actions</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {result.items.map((u) => {
                  const isMe = u.id === me?.id;
                  return (
                    <tr key={u.id}>
                      <td data-label="User">
                        <span className="person">
                          <Avatar name={u.fullName} size="sm" />
                          <span>
                            <span className="person__name">
                              {u.fullName}
                              {isMe && <span className="chip chip--muted">You</span>}
                            </span>
                            <span className="muted person__handle">@{u.userName}</span>
                          </span>
                        </span>
                      </td>
                      <td data-label="E-mail">{u.email}</td>
                      <td data-label="Joined">{formatDate(u.createdAt)}</td>
                      <td data-label="Role">
                        <span className={`role-pill role-pill--${u.role.toLowerCase()}`}>
                          {u.role === 'Admin' && <IconShield width={14} height={14} />}
                          {u.role === 'Admin' ? 'Admin' : 'Member'}
                        </span>
                      </td>
                      <td data-label="Actions" className="cell-actions">
                        {isMe ? (
                          <span className="muted" title="Another administrator must change your role.">
                            —
                          </span>
                        ) : u.role === 'Admin' ? (
                          <button
                            type="button"
                            className="btn btn--ghost btn--sm"
                            onClick={() => setPending({ user: u, role: 'User' })}
                          >
                            Make member
                          </button>
                        ) : (
                          <button
                            type="button"
                            className="btn btn--primary btn--sm"
                            onClick={() => setPending({ user: u, role: 'Admin' })}
                          >
                            Make admin
                          </button>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
            <Pagination
              page={result.page}
              totalPages={result.totalPages}
              totalCount={result.totalCount}
              pageSize={result.pageSize}
              onPageChange={goToPage}
            />
          </>
        )}
      </section>

      <ConfirmDialog
        open={pending !== null}
        title={
          pending?.role === 'Admin' ? 'Make this user an administrator?' : 'Remove administrator rights?'
        }
        confirmLabel={pending?.role === 'Admin' ? 'Make admin' : 'Make member'}
        tone={pending?.role === 'Admin' ? 'default' : 'danger'}
        busy={saving}
        onConfirm={confirmRoleChange}
        onCancel={() => setPending(null)}
      >
        {pending?.role === 'Admin' ? (
          <p>
            <strong>{pending.user.fullName}</strong> will see every task, assign tasks to anyone, manage
            categories and change other users&apos; roles.
          </p>
        ) : (
          <p>
            <strong>{pending?.user.fullName}</strong> will only see their own and assigned tasks.
          </p>
        )}
      </ConfirmDialog>
    </>
  );
}
