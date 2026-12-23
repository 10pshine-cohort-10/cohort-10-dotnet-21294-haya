import type { Task } from '../api/types';

/**
 * What the current user may do with a task, used only to show or hide buttons.
 * The API enforces the same rules (with the role read from the database) on every request.
 */
export function taskPermissions(task: Task, userId: string | undefined, isAdmin: boolean) {
  const isOwner = task.createdBy.id === userId;
  const isAssignee = task.assignedTo?.id === userId;
  return {
    canEdit: isAdmin || isOwner,
    canDelete: isAdmin || isOwner,
    canChangeStatus: isAdmin || isOwner || isAssignee,
  };
}
