import { EntityId } from './common-id.model';
import { SubTask } from './subtask.model';
import { Task, TaskExtensionRequest } from './task.model';

// Legacy mock IDs remain representable, but persistent edits reject non-UUID IDs.
// DateOnly values are yyyy-MM-dd strings on the wire, never UTC timestamps.
export interface CreateTaskRequest {
  title: string;
  description?: string | null;
  taskType?: string | null;
  projectId?: EntityId | null;
  parentTaskId?: EntityId | null;
  departmentId?: number | null;
  assigneeId?: EntityId | null;
  priorityId?: number | null;
  startDate?: string | null;
  dueDate?: string | null;
  estimatedHours?: number | null;
  source?: string | null;
  urgencyLevel?: string | null;
  securityLevel?: string | null;
  collaboratorIds?: EntityId[];
  watcherIds?: EntityId[];
  tags?: string[];
}

export interface UpdateTaskRequest extends CreateTaskRequest {
  expectedRevision: number;
  statusId: number;
  progress: number;
  actualHours?: number | null;
}
export interface TaskIdResponse { id: string; }
export interface UpdateTaskStatusRequest { statusId: number; note?: string; }
export interface TransferTaskAssigneeRequest { assigneeId: EntityId; reason?: string; }
export interface DuplicateTaskRequest { title?: string; resetPeople: boolean; resetAttachments: boolean; }
export interface AddTaskCommentRequest { content: string; isInternal?: boolean; parentCommentId?: string | null; mentionedUserIds?: string[]; }
export interface CreateTaskExtensionRequest { requestedDueDate: string | null; reason: string; }
export interface ReviewTaskExtensionRequest { approved: boolean; reviewNote?: string; }
export interface CreateSubTaskRequest { title: string; assigneeId?: EntityId; dueDate?: string | null; progress?: number; }
export interface UpdateSubTaskRequest { title?: string; assigneeId?: EntityId; dueDate?: string | null; progress?: number; done?: boolean; clearAssignee?: boolean; clearDueDate?: boolean; }

export type SubTaskDto = Omit<SubTask, 'dueDate'> & { dueDate?: string | null };
export type TaskExtensionRequestDto = Omit<TaskExtensionRequest, 'requestedDueDate' | 'requestedAt' | 'reviewedAt'> & {
  requestedDueDate: string; requestedAt: string; reviewedAt?: string | null;
};
type TaskDates = 'startDate' | 'dueDate' | 'createdAt' | 'updatedAt' | 'subtasks' | 'extensionRequests';
type RequiredTaskFields = 'id' | 'code' | 'title' | 'progress';
type NullableTaskFields = Omit<Task, TaskDates | RequiredTaskFields>;
export type TaskDto = { [K in keyof NullableTaskFields]: NullableTaskFields[K] | null } & Pick<Task, RequiredTaskFields> & {
  startDate?: string | null;
  dueDate?: string | null;
  createdAt: string;
  updatedAt?: string | null;
  subtasks: SubTaskDto[];
  extensionRequests: TaskExtensionRequestDto[];
};

export function taskFromDto(dto: TaskDto): Task {
  const dateOnly = (value?: string | null) => value ? new Date(`${value}T00:00:00`) : undefined;
  return {
    id: dto.id, code: dto.code, title: dto.title, progress: dto.progress,
    revision: dto.revision ?? 0,
    projectId: dto.projectId ?? undefined, parentTaskId: dto.parentTaskId ?? undefined,
    description: dto.description ?? undefined, taskType: dto.taskType ?? undefined,
    departmentId: dto.departmentId ?? undefined, statusId: dto.statusId ?? undefined,
    priorityId: dto.priorityId ?? undefined, urgencyLevel: dto.urgencyLevel ?? undefined,
    securityLevel: dto.securityLevel ?? undefined, reporterId: dto.reporterId ?? undefined,
    assigneeId: dto.assigneeId ?? undefined, collaboratorIds: dto.collaboratorIds ?? [],
    watcherIds: dto.watcherIds ?? [], source: dto.source ?? undefined,
    attachmentNames: dto.attachmentNames ?? [], tags: dto.tags ?? [], processingNotes: dto.processingNotes ?? [],
    subtaskProgressAutoSync: dto.subtaskProgressAutoSync ?? true,
    parentCompletionSuggested: dto.parentCompletionSuggested ?? false,
    estimatedHours: dto.estimatedHours ?? undefined, actualHours: dto.actualHours ?? undefined,
    canUpdate: dto.canUpdate ?? false, canEdit: dto.canEdit ?? false,
    canChangeDeadline: dto.canChangeDeadline ?? false, people: dto.people ?? [], blockedByCount: dto.blockedByCount ?? 0,
    startDate: dateOnly(dto.startDate), dueDate: dateOnly(dto.dueDate),
    createdAt: new Date(dto.createdAt), updatedAt: dto.updatedAt ? new Date(dto.updatedAt) : undefined,
    subtasks: (dto.subtasks ?? []).map(item => ({ ...item, dueDate: dateOnly(item.dueDate) })),
    extensionRequests: (dto.extensionRequests ?? []).map(item => ({ ...item,
      requestedDueDate: dateOnly(item.requestedDueDate)!, requestedAt: new Date(item.requestedAt),
      reviewedAt: item.reviewedAt ? new Date(item.reviewedAt) : undefined }))
  };
}
