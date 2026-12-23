import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { adminUser, json, makeTask, memberUser, mockApi, problem, session } from '../test/mockApi';
import { renderApp } from '../test/render';

const signedIn = (user = memberUser) => ({ 'POST /auth/refresh': () => json(session(user)) });
const page = <T,>(items: T[]) => ({
  items,
  page: 1,
  pageSize: 10,
  totalCount: items.length,
  totalPages: items.length ? 1 : 0,
});
const work = { id: '44444444-4444-4444-4444-444444444444', name: 'Work' };

describe('dashboard', () => {
  it('shows counts, progress and the next open tasks', async () => {
    mockApi({
      ...signedIn(adminUser),
      'GET /tasks/stats': () => json({ pending: 1, inProgress: 1, completed: 2, total: 4 }),
      'GET /tasks': ({ url }) =>
        url.searchParams.get('sortBy') === 'dueDate'
          ? json(
              page([
                makeTask({ title: 'Done one', status: 'Completed' }),
                makeTask({ id: 'b', title: 'Open one' }),
              ]),
            )
          : json(page([makeTask({ title: 'Newest' })])),
    });
    renderApp('/');

    expect(await screen.findByText(/50%/)).toBeInTheDocument();
    expect(screen.getByText(/every task in the workspace/)).toBeInTheDocument();
    expect(await screen.findByText('Open one')).toBeInTheDocument();
    expect(screen.queryByText('Done one')).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Not started yet/ })).toHaveAttribute(
      'href',
      '/tasks?status=Pending',
    );
  });

  it('offers a retry when the stats fail to load', async () => {
    let attempts = 0;
    mockApi({
      ...signedIn(),
      'GET /tasks/stats': () =>
        ++attempts === 1
          ? problem(500, 'Server error')
          : json({ pending: 0, inProgress: 0, completed: 0, total: 0 }),
      'GET /tasks': () => json(page([])),
    });
    renderApp('/');

    await userEvent.setup().click(await screen.findByRole('button', { name: 'Try again' }));
    expect(await screen.findByText(/0%/)).toBeInTheDocument();
  });
});

describe('creating and deleting tasks', () => {
  it('creates a task for a member without an assignee field', async () => {
    const { calls } = mockApi({
      ...signedIn(),
      'GET /categories': () => json([work]),
      'POST /tasks': ({ body }) =>
        json(makeTask({ ...(body as object), id: '77777777-7777-7777-7777-777777777777' }), 201),
      'GET /tasks/:id': () => json(makeTask({ title: 'Plan release' })),
    });
    renderApp('/tasks/new');
    const user = userEvent.setup();

    expect(await screen.findByRole('heading', { name: 'Create a task' })).toBeInTheDocument();
    expect(screen.queryByLabelText('Assign to')).not.toBeInTheDocument();
    await user.type(screen.getByLabelText('Title'), 'Plan release');
    await user.selectOptions(screen.getByLabelText('Category'), work.id);
    await user.selectOptions(screen.getByLabelText('Priority'), 'High');
    await user.type(screen.getByLabelText('Due date'), '2026-12-31');
    await user.click(screen.getByRole('button', { name: 'Create task' }));

    expect(await screen.findByRole('heading', { name: 'Plan release' })).toBeInTheDocument();
    const body = calls.find((c) => c.method === 'POST' && c.path === '/tasks')?.body as Record<
      string,
      unknown
    >;
    expect(body).toMatchObject({
      title: 'Plan release',
      categoryId: work.id,
      priority: 'High',
      assignedToId: null,
      description: null,
    });
    expect(typeof body.dueDate).toBe('string');
  });

  it('asks for confirmation and deletes a task', async () => {
    const task = makeTask();
    const { calls } = mockApi({
      ...signedIn(),
      'GET /tasks/:id': () => json(task),
      'DELETE /tasks/:id': () => new Response(null, { status: 204 }),
      'GET /tasks': () => json(page([])),
      'GET /categories': () => json([]),
    });
    renderApp(`/tasks/${task.id}`);
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: /Delete/ }));
    const dialog = screen.getByRole('dialog', { hidden: true });
    await user.click(within(dialog).getByRole('button', { name: 'Delete task', hidden: true }));

    expect(await screen.findByRole('heading', { name: 'Tasks' })).toBeInTheDocument();
    expect(calls.some((c) => c.method === 'DELETE')).toBe(true);
    expect(await screen.findByText('Task deleted.')).toBeInTheDocument();
  });

  it('blocks editing for users who may only change the status', async () => {
    const task = makeTask({ createdBy: { id: adminUser.id, fullName: adminUser.fullName } });
    mockApi({ ...signedIn(), 'GET /tasks/:id': () => json(task), 'GET /categories': () => json([]) });
    renderApp(`/tasks/${task.id}/edit`);
    expect(await screen.findByRole('heading', { name: 'You cannot edit this task' })).toBeInTheDocument();
  });
});

describe('profile', () => {
  it('shows the profile and signs out after a password change', async () => {
    mockApi({
      ...signedIn(),
      'GET /users/me': () => json(memberUser),
      'POST /auth/change-password': () => new Response(null, { status: 204 }),
    });
    renderApp('/profile');
    const user = userEvent.setup();

    expect(await screen.findByText('bilal@example.com')).toBeInTheDocument();
    await user.type(screen.getByLabelText('Current password'), 'calm river stones 42');
    await user.type(screen.getByLabelText('New password'), 'quiet forest paths 77');
    await user.type(screen.getByLabelText('Confirm new password'), 'quiet forest paths 77');
    await user.click(screen.getByRole('button', { name: 'Update password' }));

    expect(await screen.findByText(/Password changed/)).toBeInTheDocument();
  });

  it('shows the API error on the current password field', async () => {
    mockApi({
      ...signedIn(),
      'GET /users/me': () => json(memberUser),
      'POST /auth/change-password': () =>
        problem(400, 'Validation', { currentPassword: ['Current password is incorrect.'] }),
    });
    renderApp('/profile');
    const user = userEvent.setup();

    await user.type(await screen.findByLabelText('Current password'), 'not my password');
    await user.type(screen.getByLabelText('New password'), 'quiet forest paths 77');
    await user.type(screen.getByLabelText('Confirm new password'), 'quiet forest paths 77');
    await user.click(screen.getByRole('button', { name: 'Update password' }));

    expect(await screen.findByText('Current password is incorrect.')).toBeInTheDocument();
  });

  it('signs out from the profile page', async () => {
    const { calls } = mockApi({
      ...signedIn(),
      'GET /users/me': () => json(memberUser),
      'POST /auth/logout': () => new Response(null, { status: 204 }),
    });
    renderApp('/profile');

    await screen.findByText('bilal@example.com');
    const buttons = screen.getAllByRole('button', { name: 'Sign out' });
    await userEvent.setup().click(buttons.at(-1) as HTMLElement);

    expect(await screen.findByRole('heading', { name: 'Welcome back' })).toBeInTheDocument();
    expect(calls.find((c) => c.path === '/auth/logout')?.headers.get('X-Requested-With')).toBe(
      'XMLHttpRequest',
    );
  });
});

describe('admin pages', () => {
  it('promotes a member after confirmation', async () => {
    const member = { ...memberUser, createdAt: '2026-12-01T00:00:00Z' };
    let promoted = false;
    const { calls } = mockApi({
      ...signedIn(adminUser),
      'GET /users': () => json(page([{ ...member, role: promoted ? 'Admin' : 'User' }])),
      'PATCH /users/:id/role': () => {
        promoted = true;
        return new Response(null, { status: 204 });
      },
    });
    renderApp('/admin/users');
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'Make admin' }));
    const dialog = screen.getByRole('dialog', { hidden: true });
    await user.click(within(dialog).getByRole('button', { name: 'Make admin', hidden: true }));

    expect(await screen.findByText('Bilal Ahmed is now an administrator.')).toBeInTheDocument();
    expect(calls.find((c) => c.method === 'PATCH')?.body).toEqual({ role: 'Admin' });
    await waitFor(() => expect(screen.getByRole('button', { name: 'Make member' })).toBeInTheDocument());
  });

  it('searches users on the server', async () => {
    const { calls } = mockApi({ ...signedIn(adminUser), 'GET /users': () => json(page([])) });
    renderApp('/admin/users');

    await userEvent.setup().type(await screen.findByLabelText('Search users'), 'sara');

    await waitFor(() => expect(calls.some((c) => c.search.includes('search=sara'))).toBe(true));
    expect(await screen.findByText('No users found')).toBeInTheDocument();
  });

  it('adds, renames and explains why a used category cannot be deleted', async () => {
    let categories = [work];
    mockApi({
      ...signedIn(adminUser),
      'GET /categories': () => json(categories),
      'POST /categories': ({ body }) => {
        const created = { id: '88888888-8888-8888-8888-888888888888', name: (body as { name: string }).name };
        categories = [...categories, created];
        return json(created, 201);
      },
      'PUT /categories/:id': ({ body }) => {
        categories = categories.map((c) =>
          c.id === work.id ? { ...c, name: (body as { name: string }).name } : c,
        );
        return json(categories[0]);
      },
      'DELETE /categories/:id': () => problem(409, 'This category is still used by tasks.'),
    });
    renderApp('/admin/categories');
    const user = userEvent.setup();

    await user.type(await screen.findByPlaceholderText('e.g. Research'), 'Research');
    await user.click(screen.getByRole('button', { name: 'Add' }));
    expect(await screen.findByText('Research')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Rename Work' }));
    const input = screen.getByDisplayValue('Work');
    await user.clear(input);
    await user.type(input, 'Office');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Office')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Delete Office' }));
    const dialog = screen.getByRole('dialog', { hidden: true });
    await user.click(within(dialog).getByRole('button', { name: 'Delete category', hidden: true }));
    expect(await screen.findByText('This category is still used by tasks.')).toBeInTheDocument();
  });

  it('shows a duplicate-name error from the API on the field', async () => {
    mockApi({
      ...signedIn(adminUser),
      'GET /categories': () => json([work]),
      'POST /categories': () => problem(409, 'A category with this name already exists.'),
    });
    renderApp('/admin/categories');
    const user = userEvent.setup();

    await user.type(await screen.findByPlaceholderText('e.g. Research'), 'work');
    await user.click(screen.getByRole('button', { name: 'Add' }));

    expect(await screen.findByText('A category with this name already exists.')).toBeInTheDocument();
  });
});

describe('not found', () => {
  it('renders the 404 page inside the app', async () => {
    mockApi(signedIn());
    renderApp('/does-not-exist');
    expect(await screen.findByRole('heading', { name: /not on the docket/ })).toBeInTheDocument();
  });
});
