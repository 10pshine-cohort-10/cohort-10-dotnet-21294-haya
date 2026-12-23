import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { adminUser, json, makeTask, memberUser, mockApi, problem, session } from './test/mockApi';
import { renderApp } from './test/render';

const emptyPage = { items: [], page: 1, pageSize: 10, totalCount: 0, totalPages: 0 };
const stats = { pending: 3, inProgress: 1, completed: 4, total: 8 };

function signedOut() {
  return { 'POST /auth/refresh': () => problem(401, 'Invalid session') };
}

function signedIn(user = memberUser) {
  return { 'POST /auth/refresh': () => json(session(user)) };
}

describe('routing and authentication', () => {
  it('sends anonymous visitors to the login page', async () => {
    mockApi(signedOut());
    renderApp('/tasks');
    expect(await screen.findByRole('heading', { name: 'Welcome back' })).toBeInTheDocument();
  });

  it('restores the session from the refresh cookie after a reload', async () => {
    mockApi({
      ...signedIn(),
      'GET /tasks/stats': () => json(stats),
      'GET /tasks': () => json(emptyPage),
    });
    renderApp('/');
    expect(await screen.findByRole('heading', { name: /Bilal/ })).toBeInTheDocument();
    expect(await screen.findByText('4')).toBeInTheDocument();
  });

  it('logs in, then returns to the page the user wanted', async () => {
    const { calls } = mockApi({
      ...signedOut(),
      'POST /auth/login': () => json(session()),
      'GET /tasks': () => json(emptyPage),
      'GET /categories': () => json([]),
    });
    renderApp('/tasks');
    const user = userEvent.setup();

    await user.type(await screen.findByLabelText('User name or e-mail'), 'bilal');
    await user.type(screen.getByLabelText('Password'), 'calm river stones 42');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByRole('heading', { name: 'Tasks' })).toBeInTheDocument();
    expect(calls.find((c) => c.path === '/auth/login')?.body).toEqual({
      userNameOrEmail: 'bilal',
      password: 'calm river stones 42',
    });
  });

  it('shows one generic message for wrong credentials', async () => {
    mockApi({ ...signedOut(), 'POST /auth/login': () => problem(401, 'Invalid credentials') });
    renderApp('/login');
    const user = userEvent.setup();

    await user.type(await screen.findByLabelText('User name or e-mail'), 'bilal');
    await user.type(screen.getByLabelText('Password'), 'wrong');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(/Incorrect user name, e-mail or password/);
  });

  it('validates the login form before calling the API', async () => {
    const { calls } = mockApi(signedOut());
    renderApp('/login');
    await userEvent.setup().click(await screen.findByRole('button', { name: 'Sign in' }));

    expect(await screen.findByText('Enter your user name or e-mail.')).toBeInTheDocument();
    expect(calls.some((c) => c.path === '/auth/login')).toBe(false);
  });

  it('hides admin pages and links from members', async () => {
    mockApi({
      ...signedIn(memberUser),
      'GET /tasks/stats': () => json(stats),
      'GET /tasks': () => json(emptyPage),
    });
    renderApp('/admin/users');

    expect(await screen.findByRole('heading', { name: /Bilal/ })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /Users/ })).not.toBeInTheDocument();
  });

  it('shows admin navigation to administrators', async () => {
    mockApi({
      ...signedIn(adminUser),
      'GET /users': () =>
        json({
          ...emptyPage,
          items: [{ ...adminUser, createdAt: '2026-12-01T00:00:00Z' }],
          totalCount: 1,
          totalPages: 1,
        }),
    });
    renderApp('/admin/users');

    expect(await screen.findByRole('heading', { name: 'Users' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Categories/ })).toBeInTheDocument();
    expect(await screen.findByText('You')).toBeInTheDocument();
  });
});

describe('registration', () => {
  it('maps API field errors back onto the form', async () => {
    mockApi({
      ...signedOut(),
      'POST /auth/register': () =>
        problem(400, 'Validation', { Password: ['This password is too common. Choose another one.'] }),
    });
    renderApp('/register');
    const user = userEvent.setup();

    await user.type(await screen.findByLabelText('Full name'), 'New Person');
    await user.type(screen.getByLabelText('E-mail'), 'new@example.com');
    await user.type(screen.getByLabelText('User name'), 'new.person');
    await user.type(screen.getByLabelText('Password'), 'welcome12345');
    await user.type(screen.getByLabelText('Confirm password'), 'welcome12345');
    await user.click(screen.getByRole('button', { name: 'Create account' }));

    expect(await screen.findByText('This password is too common. Choose another one.')).toBeInTheDocument();
  });
});

describe('tasks', () => {
  it('passes URL filters to the API and renders the rows', async () => {
    const { calls } = mockApi({
      ...signedIn(),
      'GET /categories': () => json([]),
      'GET /tasks': () => json({ items: [makeTask()], page: 1, pageSize: 10, totalCount: 1, totalPages: 1 }),
    });
    renderApp('/tasks?status=Pending&sortBy=priority&sortDir=asc&categoryId=not-a-guid');

    expect(await screen.findByRole('link', { name: 'Write tests' })).toBeInTheDocument();
    const query = new URLSearchParams(calls.find((c) => c.path === '/tasks')?.search);
    expect(query.get('status')).toBe('Pending');
    expect(query.get('sortBy')).toBe('priority');
    expect(query.get('sortDir')).toBe('asc');
    expect(query.has('categoryId')).toBe(false);
  });

  it('pre-selects the saved category and assignee when editing (regression)', async () => {
    const task = makeTask({
      createdBy: { id: adminUser.id, fullName: adminUser.fullName },
      assignedTo: { id: memberUser.id, fullName: memberUser.fullName },
    });
    mockApi({
      ...signedIn(adminUser),
      'GET /tasks/:id': () => json(task),
      'GET /categories': () =>
        json([{ id: '55555555-5555-5555-5555-555555555555', name: 'Study' }, task.category]),
      'GET /users': () =>
        json({
          ...emptyPage,
          items: [{ ...memberUser, createdAt: '2026-12-01T00:00:00Z' }],
          totalCount: 1,
          totalPages: 1,
        }),
    });
    renderApp(`/tasks/${task.id}/edit`);

    expect(await screen.findByLabelText('Category')).toHaveValue(task.category?.id);
    expect(screen.getByLabelText('Assign to')).toHaveValue(memberUser.id);
  });

  it('sends the row version and reports conflicts when saving a stale task', async () => {
    const task = makeTask();
    const { calls } = mockApi({
      ...signedIn(),
      'GET /tasks/:id': () => json(task),
      'GET /categories': () => json([task.category]),
      'PUT /tasks/:id': () => problem(409, 'The task was changed by someone else.'),
    });
    renderApp(`/tasks/${task.id}/edit`);
    const user = userEvent.setup();

    const title = await screen.findByLabelText('Title');
    await user.clear(title);
    await user.type(title, 'Renamed');
    await user.click(screen.getByRole('button', { name: 'Save changes' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(/Someone else saved this task/);
    const put = calls.find((c) => c.method === 'PUT');
    expect(put?.body).toMatchObject({
      title: 'Renamed',
      rowVersion: task.rowVersion,
      categoryId: task.category?.id,
    });
  });

  it('lets an assignee change the status but not edit or delete', async () => {
    const task = makeTask({
      createdBy: { id: adminUser.id, fullName: adminUser.fullName },
      assignedTo: { id: memberUser.id, fullName: memberUser.fullName },
    });
    const { calls } = mockApi({
      ...signedIn(memberUser),
      'GET /tasks/:id': () => json(task),
      'PATCH /tasks/:id/status': () => json({ ...task, status: 'Completed', rowVersion: 'AAAAAAAAB9I=' }),
    });
    renderApp(`/tasks/${task.id}`);

    const group = await screen.findByRole('group', { name: 'Update status' });
    expect(screen.queryByRole('link', { name: /Edit/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Delete/ })).not.toBeInTheDocument();

    await userEvent.setup().click(within(group).getByRole('button', { name: 'Completed' }));

    await waitFor(() =>
      expect(within(group).getByRole('button', { name: 'Completed' })).toHaveAttribute(
        'aria-pressed',
        'true',
      ),
    );
    expect(calls.find((c) => c.method === 'PATCH')?.body).toEqual({
      status: 'Completed',
      rowVersion: task.rowVersion,
    });
  });

  it('shows "not found" for tasks the user cannot see', async () => {
    mockApi({ ...signedIn(), 'GET /tasks/:id': () => problem(404, 'Not Found') });
    renderApp('/tasks/66666666-6666-6666-6666-666666666666');
    expect(await screen.findByRole('heading', { name: 'Task not found' })).toBeInTheDocument();
  });

  it('renders task descriptions as text, never as HTML', async () => {
    const task = makeTask({ description: '<img src=x onerror="alert(1)">' });
    mockApi({ ...signedIn(), 'GET /tasks/:id': () => json(task) });
    const { container } = renderApp(`/tasks/${task.id}`);

    expect(await screen.findByText('<img src=x onerror="alert(1)">')).toBeInTheDocument();
    expect(container.querySelector('img')).toBeNull();
  });
});
