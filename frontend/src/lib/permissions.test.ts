import { describe, expect, it } from 'vitest';
import { adminUser, makeTask, memberUser } from '../test/mockApi';
import { taskPermissions } from './permissions';

describe('taskPermissions', () => {
  it('lets the owner and admins edit and delete', () => {
    const task = makeTask();
    expect(taskPermissions(task, memberUser.id, false)).toEqual({
      canEdit: true,
      canDelete: true,
      canChangeStatus: true,
    });
    expect(taskPermissions(task, adminUser.id, true).canEdit).toBe(true);
  });

  it('lets an assignee change only the status', () => {
    const task = makeTask({
      createdBy: { id: adminUser.id, fullName: adminUser.fullName },
      assignedTo: { id: memberUser.id, fullName: memberUser.fullName },
    });
    expect(taskPermissions(task, memberUser.id, false)).toEqual({
      canEdit: false,
      canDelete: false,
      canChangeStatus: true,
    });
  });

  it('gives an unrelated user nothing', () => {
    expect(taskPermissions(makeTask(), 'someone-else', false)).toEqual({
      canEdit: false,
      canDelete: false,
      canChangeStatus: false,
    });
  });
});
