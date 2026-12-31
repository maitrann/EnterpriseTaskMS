import { BigIntId, EntityId, Uuid } from './common-id.model';

export interface TaskFormSelectOption<T = string | number> { value: T; label: string; helper?: string; }
export interface TaskMemberOption { id: EntityId; label: string; role: string; departmentId: BigIntId; departmentName?: string | null; }
export interface TaskDepartmentOption { id: BigIntId; label: string; }
export interface TaskPermissions { canCreate: boolean; canAssign: boolean; canClose: boolean; canReopen: boolean; }
export const NO_TASK_PERMISSIONS: TaskPermissions = { canCreate: false, canAssign: false, canClose: false, canReopen: false };
export interface TaskFormOptions {
  taskTypes: TaskFormSelectOption<string>[];
  departments: TaskDepartmentOption[];
  users: TaskMemberOption[];
  priorities: TaskFormSelectOption<BigIntId>[];
  urgencyLevels: TaskFormSelectOption<string>[];
  securityLevels: TaskFormSelectOption<string>[];
  sources: TaskFormSelectOption<string>[];
  /** Decided by the server from the permissions of the signed-in user. */
  permissions: TaskPermissions;
  /** Labels in use on work this user can see. */
  tags?: string[];
}

export interface CreateTaskInput {
  title: string;
  description?: string;
  taskType?: string;
  departmentId?: BigIntId;
  assigneeId?: EntityId;
  collaboratorIds?: EntityId[];
  coAssigneeIds?: Uuid[];
  watcherIds: EntityId[];
  startDate?: Date;
  dueDate?: Date;
  priorityId?: BigIntId;
  urgencyLevel?: string;
  securityLevel?: string;
  /** Sent after the task exists. */
  files?: File[];
  tags: string[];
  estimatedHours?: number;
  projectId?: EntityId;
  parentTaskId?: EntityId;
  source?: string;
}
