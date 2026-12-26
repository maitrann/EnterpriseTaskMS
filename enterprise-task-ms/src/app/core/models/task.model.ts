import { BigIntId, EntityId, Uuid } from './common-id.model';
import { SubTask } from './subtask.model';
import { TaskMemberOption } from './task-form.model';

export type TaskExtensionRequestStatus = 'pending' | 'approved' | 'rejected';
export type TaskAssignmentType = 'assignee' | 'co_assignee' | 'watcher';

export interface TaskAssignment {
  userId: Uuid;
  assignmentType: TaskAssignmentType;
  assignedBy?: Uuid;
  assignedAt: Date;
}

export interface TaskExtensionRequest {
  id: EntityId;
  requestedDueDate: Date;
  reason: string;
  status: TaskExtensionRequestStatus;
  requestedByUserId?: EntityId;
  requestedAt: Date;
  reviewedByUserId?: EntityId;
  reviewedAt?: Date;
  reviewNote?: string;
}

export interface Task {
  id: EntityId;
  code: string;
  projectId?: EntityId;
  parentTaskId?: EntityId;
  title: string;
  description?: string;
  taskType?: string;
  departmentId?: BigIntId;
  statusId?: BigIntId;
  priorityId?: BigIntId;
  urgencyLevel?: string;
  securityLevel?: string;
  reporterId?: EntityId;
  createdBy?: EntityId;
  // New schema shape
  assignments?: TaskAssignment[];
  // Transitional legacy shape
  assigneeId?: EntityId;
  collaboratorIds?: EntityId[];
  watcherIds?: EntityId[];
  startDate?: Date;
  dueDate?: Date;
  progress: number;
  revision?: number;
  source?: string;
  attachmentNames?: string[];
  tags?: string[];
  processingNotes?: string[];
  extensionRequests?: TaskExtensionRequest[];
  subtasks?: SubTask[];
  subtaskProgressAutoSync?: boolean;
  parentCompletionSuggested?: boolean;
  estimatedHours?: number;
  actualHours?: number;
  /** Decided by the server: change status and checklist / edit the form / set the deadline and answer extension requests. */
  canUpdate?: boolean;
  canEdit?: boolean;
  canChangeDeadline?: boolean;
  /** People on this task, named even when the reader may not browse the staff list. */
  people?: TaskMemberOption[];
  createdAt: Date;
  updatedAt?: Date;
}
