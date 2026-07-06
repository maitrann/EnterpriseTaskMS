import { Injectable, computed, inject, signal } from '@angular/core';

import {
  TASK_STATUS_IDS,
  TASK_TERMINAL_STATUS_IDS,
  canTransitionTaskStatus,
  getTaskStatusLabel
} from '../constants/task-status.constants';
import { EntityId } from '../models/common-id.model';
import {
  ApiPagedResult,
  DuplicateTaskRequest,
  TaskListQuery,
  TaskSubTaskMutationResponse,
  UpdateTaskRequest
} from '../models/task-api-contract.model';
import { CreateTaskInput, TaskFormOptions } from '../models/task-form.model';
import { TaskActivity } from '../models/task-activity.model';
import { SubTask, SubTaskInput } from '../models/subtask.model';
import { Task, TaskExtensionRequest } from '../models/task.model';
import { AuthService } from './auth.service';
import { TaskApiClient } from './task-api.client';
import { TaskStateStore } from './task-state.store';

export type TaskActionResult = {
  success: boolean;
  message?: string;
  task?: Task;
};

const DEFAULT_TASK_LIST_QUERY: Required<Pick<TaskListQuery, 'page' | 'pageSize' | 'sortBy' | 'sortDirection'>> = {
  page: 1,
  pageSize: 20,
  sortBy: 'CreatedAt',
  sortDirection: 'Desc'
};

@Injectable({ providedIn: 'root' })
export class TaskService {
  private readonly authService = inject(AuthService);
  private readonly taskApi = inject(TaskApiClient);
  private readonly taskState = inject(TaskStateStore);
  private pendingTaskRollback?: { tasks: Task[]; activities: TaskActivity[] };
  private taskListRequestId = 0;

  readonly tasks = this.taskState.tasks;
  readonly activities = this.taskState.activities;
  readonly formOptions = this.taskState.formOptions;
  readonly mutationError = signal<string | null>(null);
  readonly taskListQuery = signal<TaskListQuery>({ ...DEFAULT_TASK_LIST_QUERY });
  readonly taskPage = signal<ApiPagedResult<Task> | null>(null);
  readonly isTaskListLoading = signal(false);

  readonly activeTasks = computed(() =>
    this.tasks().filter((task) => !TASK_TERMINAL_STATUS_IDS.includes(task.statusId ?? -1))
  );

  constructor() {
    void this.loadFromApi();
  }

  async loadFromApi() {
    await this.loadTaskList(this.taskListQuery(), { includeSnapshotData: true });
  }

  async loadTaskList(query: TaskListQuery = this.taskListQuery(), options: { includeSnapshotData?: boolean } = {}) {
    const normalizedQuery = this.normalizeTaskListQuery(query);
    const requestId = ++this.taskListRequestId;
    this.taskListQuery.set(normalizedQuery);
    this.isTaskListLoading.set(true);

    try {
      if (options.includeSnapshotData) {
        const { taskPage, activities, formOptions } = await this.taskApi.loadSnapshot(normalizedQuery);
        if (requestId !== this.taskListRequestId) {
          return;
        }

        if (taskPage.items.length || taskPage.totalItems > 0 || !this.tasks().length) {
          this.applyTaskPage(taskPage);
        }

        if (activities.length) {
          this.activities.set(activities.map((activity) => ({ ...activity, createdAt: new Date(activity.createdAt) })));
        }

        if (this.hasFormOptions(formOptions)) {
          this.formOptions.set(formOptions);
        }
      } else {
        const taskPage = await this.taskApi.loadTasks(normalizedQuery);
        if (requestId !== this.taskListRequestId) {
          return;
        }

        this.applyTaskPage(taskPage);
      }
    } catch {
      // Keep the current state unchanged when the API is not reachable.
    } finally {
      if (requestId === this.taskListRequestId) {
        this.isTaskListLoading.set(false);
      }
    }
  }

  updateTaskListQuery(patch: TaskListQuery) {
    return this.loadTaskList({
      ...this.taskListQuery(),
      ...patch
    });
  }

  private hasFormOptions(formOptions: TaskFormOptions) {
    return [
      formOptions.taskTypes,
      formOptions.departments,
      formOptions.users,
      formOptions.priorities,
      formOptions.urgencyLevels,
      formOptions.securityLevels,
      formOptions.sources
    ].some((items) => items.length > 0);
  }

  getAll() {
    return this.tasks();
  }

  getById(id: EntityId) {
    return this.tasks().find((task) => task.id === id) ?? null;
  }

  getActivitiesByTaskId(taskId: EntityId) {
    return this.activities().filter((activity) => activity.taskId === taskId);
  }

  getSubtasksByTaskId(taskId: EntityId) {
    const task = this.getById(taskId);
    return task ? this.cloneSubtasks(this.getTaskSubtasks(task)) : [];
  }

  getParentTaskOptions(currentTaskId?: EntityId) {
    return this.tasks()
      .filter((task) => task.id !== currentTaskId)
      .map((task) => ({
        value: task.id,
        label: `${task.code} - ${task.title}`
      }));
  }

  async createTask(input: CreateTaskInput): Promise<TaskActionResult> {
    this.mutationError.set(null);

    try {
      const response = await this.taskApi.createTask({
        title: input.title,
        description: input.description,
        taskType: input.taskType,
        projectId: this.toApiUuid(input.projectId),
        parentTaskId: this.toApiUuid(input.parentTaskId),
        departmentId: input.departmentId,
        assigneeId: this.toApiUuid(input.assigneeId),
        priorityId: input.priorityId,
        urgencyLevel: input.urgencyLevel,
        securityLevel: input.securityLevel,
        startDate: this.toApiDate(input.startDate),
        dueDate: this.toApiDate(input.dueDate),
        estimatedHours: input.estimatedHours,
        source: input.source,
        collaboratorIds: this.toApiUuids(input.collaboratorIds),
        watcherIds: this.toApiUuids(input.watcherIds),
        tags: input.tags
      });

      const persistedTask = await this.taskApi.getTask(response.id).then((task) => this.normalizeTask(task));
      this.tasks.update((tasks) => [persistedTask, ...tasks.filter((task) => task.id !== persistedTask.id)]);
      this.recordActivity(persistedTask.id, 'CREATE_TASK', undefined, persistedTask.title);

      return {
        success: true,
        task: persistedTask
      };
    } catch {
      this.mutationError.set('Khong the tao cong viec. Vui long kiem tra API hoac thu lai.');

      return {
        success: false,
        message: 'Khong the tao cong viec. Vui long kiem tra API hoac thu lai.'
      };
    }
  }

  acceptTask(taskId: EntityId) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    if (task.statusId !== TASK_STATUS_IDS.CHO_TIEP_NHAN) {
      return {
        success: false,
        message: 'Chỉ nhận việc đang ở trạng thái Chờ tiếp nhận.'
      };
    }

    const result = this.applyTaskAction(
      task,
      (current) => ({
        ...current,
        statusId: TASK_STATUS_IDS.DANG_XU_LY,
        progress: Math.max(current.progress, 5)
      }),
      'accept_task',
      'Chờ tiếp nhận',
      'Đang xử lý'
    );
    return result;
  }

  rejectAcceptance(taskId: EntityId, reason: string) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    if (task.statusId !== TASK_STATUS_IDS.CHO_TIEP_NHAN) {
      return {
        success: false,
        message: 'Chỉ từ chối tiếp nhận khi công việc đang chờ tiếp nhận.'
      };
    }

    const note = reason.trim() || 'Từ chối tiếp nhận công việc.';
    const result = this.applyTaskAction(
      task,
      (current) => ({
        ...current,
        statusId: TASK_STATUS_IDS.TAM_DUNG,
        processingNotes: [`Từ chối tiếp nhận: ${note}`, ...(current.processingNotes ?? [])]
      }),
      'reject_acceptance',
      'Chờ tiếp nhận',
      'Tạm dừng chờ điều phối lại'
    );
    return result;
  }

  requestExtension(taskId: EntityId, dueDate: Date, reason: string) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    const note = reason.trim() || 'Xin gia hạn thời hạn xử lý.';
    const pendingRequest = (task.extensionRequests ?? []).find((request) => request.status === 'pending');

    if (pendingRequest) {
      return {
        success: false,
        message: 'Công việc đang có một yêu cầu gia hạn chờ duyệt.'
      };
    }

    const extensionRequest: TaskExtensionRequest = {
      id: Date.now(),
      requestedDueDate: dueDate,
      reason: note,
      status: 'pending',
      requestedByUserId: this.authService.user()?.id ?? 1,
      requestedAt: new Date()
    };

    const result = this.applyTaskAction(
      task,
      (current) => ({
        ...current,
        extensionRequests: [extensionRequest, ...(current.extensionRequests ?? [])],
        processingNotes: [`Xin gia hạn đến ${this.formatDate(dueDate)}: ${note}`, ...(current.processingNotes ?? [])]
      }),
      'request_extension',
      task.dueDate ? this.formatDate(task.dueDate) : 'Chưa có hạn',
      this.formatDate(dueDate)
    );

    if (result.success) {
      this.persistTaskMutation(
        this.taskApi
        .requestExtension(taskId, {
          requestedDueDate: this.toApiDate(dueDate),
          reason: note
        })
      );
    }

    return result;
  }

  approveExtensionRequest(taskId: EntityId, requestId: EntityId, note: string) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    if (!this.canReviewTask(task)) {
      return {
        success: false,
        message: 'Chỉ người giao việc hoặc tài khoản có quyền đặc biệt mới được duyệt gia hạn.'
      };
    }

    const extensionRequest = (task.extensionRequests ?? []).find((request) => request.id === requestId);

    if (!extensionRequest || extensionRequest.status !== 'pending') {
      return {
        success: false,
        message: 'Không tìm thấy yêu cầu gia hạn đang chờ duyệt.'
      };
    }

    const reviewNote = note.trim();
    const result = this.applyTaskAction(
      task,
      (current) => ({
        ...current,
        dueDate: extensionRequest.requestedDueDate,
        extensionRequests: (current.extensionRequests ?? []).map((request) =>
          request.id === requestId
            ? {
                ...request,
                status: 'approved',
                reviewedByUserId: this.authService.user()?.id ?? 1,
                reviewedAt: new Date(),
                reviewNote
              }
            : request
        ),
        processingNotes: [
          `Duyệt gia hạn đến ${this.formatDate(extensionRequest.requestedDueDate)}${reviewNote ? `: ${reviewNote}` : ''}`,
          ...(current.processingNotes ?? [])
        ]
      }),
      'approve_extension',
      task.dueDate ? this.formatDate(task.dueDate) : 'Chưa có hạn',
      this.formatDate(extensionRequest.requestedDueDate)
    );

    if (result.success) {
      this.persistTaskMutation(
        this.taskApi
        .reviewExtension(taskId, requestId, {
          approved: true,
          reviewNote
        })
      );
    }

    return result;
  }

  rejectExtensionRequest(taskId: EntityId, requestId: EntityId, note: string) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    if (!this.canReviewTask(task)) {
      return {
        success: false,
        message: 'Chỉ người giao việc hoặc tài khoản có quyền đặc biệt mới được từ chối gia hạn.'
      };
    }

    const extensionRequest = (task.extensionRequests ?? []).find((request) => request.id === requestId);

    if (!extensionRequest || extensionRequest.status !== 'pending') {
      return {
        success: false,
        message: 'Không tìm thấy yêu cầu gia hạn đang chờ duyệt.'
      };
    }

    const reviewNote = note.trim() || 'Không duyệt yêu cầu gia hạn.';
    const result = this.applyTaskAction(
      task,
      (current) => ({
        ...current,
        extensionRequests: (current.extensionRequests ?? []).map((request) =>
          request.id === requestId
            ? {
                ...request,
                status: 'rejected',
                reviewedByUserId: this.authService.user()?.id ?? 1,
                reviewedAt: new Date(),
                reviewNote
              }
            : request
        ),
        processingNotes: [`Từ chối gia hạn: ${reviewNote}`, ...(current.processingNotes ?? [])]
      }),
      'reject_extension',
      this.formatDate(extensionRequest.requestedDueDate),
      reviewNote
    );

    if (result.success) {
      this.persistTaskMutation(
        this.taskApi
        .reviewExtension(taskId, requestId, {
          approved: false,
          reviewNote
        })
      );
    }

    return result;
  }

  transferAssignee(taskId: EntityId, assigneeId: EntityId, reason: string) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    if (!assigneeId) {
      return {
        success: false,
        message: 'Cần chọn người xử lý mới.'
      };
    }

    const note = reason.trim();
    const result = this.applyTaskAction(
      task,
      (current) => ({
        ...current,
        assigneeId,
        statusId: current.statusId === TASK_STATUS_IDS.TAM_DUNG ? TASK_STATUS_IDS.CHO_TIEP_NHAN : current.statusId,
        processingNotes: note ? [`Chuyển người xử lý: ${note}`, ...(current.processingNotes ?? [])] : current.processingNotes
      }),
      'transfer_assignee',
      task.assigneeId ? `User ${task.assigneeId}` : 'Chưa chọn',
      `User ${assigneeId}`
    );

    if (result.success) {
      this.persistTaskMutation(this.taskApi.transferAssignee(taskId, { assigneeId, reason: note }));
    }

    return result;
  }

  async createSubtask(taskId: EntityId, input: SubTaskInput): Promise<TaskActionResult> {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    const title = input.title.trim();
    if (!title) {
      return {
        success: false,
        message: 'Cần nhập tên nhiệm vụ con.'
      };
    }

    const deadlineCheck = this.validateSubtaskDeadline(task, input.dueDate);
    if (!deadlineCheck.success) {
      return deadlineCheck;
    }

    const subtasks = this.getTaskSubtasks(task);
    const now = Date.now();
    const progress = this.normalizeProgress(input.progress ?? 0);
    const nextSubtask: SubTask = {
      id: this.createLocalId(now),
      taskId,
      title,
      assigneeId: input.assigneeId,
      dueDate: input.dueDate,
      progress,
      done: progress === 100,
      createdAt: now,
      updatedAt: now,
      completedAt: progress === 100 ? now : undefined,
      order: subtasks.length + 1
    };

    const result = this.applyTaskAction(
      task,
      (current) =>
        this.withSubtaskRollup({
          ...current,
          subtasks: [...subtasks, nextSubtask]
        }),
      'subtask_create',
      'Tạo mới',
      title
    );

    if (result.success) {
      return await this.persistSubtaskMutation(
        this.taskApi.createSubtask(taskId, {
          title,
          assigneeId: input.assigneeId,
          dueDate: this.toApiDate(input.dueDate),
          progress
        })
      );
    }

    return result;
  }

  async updateSubtask(taskId: EntityId, subtaskId: EntityId, changes: Partial<SubTaskInput>): Promise<TaskActionResult> {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    const subtasks = this.getTaskSubtasks(task);
    const subtask = subtasks.find((item) => item.id === subtaskId);
    if (!subtask) {
      return {
        success: false,
        message: 'Không tìm thấy nhiệm vụ con.'
      };
    }

    const title = changes.title?.trim() ?? subtask.title;
    if (!title) {
      return {
        success: false,
        message: 'Cần nhập tên nhiệm vụ con.'
      };
    }

    const dueDate = changes.dueDate === undefined ? subtask.dueDate : changes.dueDate;
    const deadlineCheck = this.validateSubtaskDeadline(task, dueDate);
    if (!deadlineCheck.success) {
      return deadlineCheck;
    }

    const progress = this.normalizeProgress(changes.progress ?? subtask.progress);
    const activityChange = this.getSubtaskActivityChange(subtask, {
      title,
      assigneeId: changes.assigneeId === undefined ? subtask.assigneeId : changes.assigneeId,
      dueDate,
      progress
    });

    if (!activityChange) {
      return {
        success: true,
        task
      };
    }

    const now = Date.now();

    const result = this.applyTaskAction(
      task,
      (current) =>
        this.withSubtaskRollup({
          ...current,
          subtasks: subtasks.map((item) =>
            item.id === subtaskId
              ? {
                  ...item,
                  title,
                  assigneeId: changes.assigneeId === undefined ? item.assigneeId : changes.assigneeId,
                  dueDate,
                  progress,
                  done: progress === 100,
                  updatedAt: now,
                  completedAt: progress === 100 ? item.completedAt ?? now : undefined
                }
              : item
          )
        }),
      'subtask_update',
      activityChange.oldValue,
      activityChange.newValue
    );

    if (result.success) {
      return await this.persistSubtaskMutation(
        this.taskApi.updateSubtask(taskId, subtaskId, {
          title,
          assigneeId: changes.assigneeId === undefined ? subtask.assigneeId : changes.assigneeId,
          dueDate: this.toApiDate(dueDate),
          progress,
          done: progress === 100
        })
      );
    }

    return result;
  }

  async toggleSubtaskDone(taskId: EntityId, subtaskId: EntityId): Promise<TaskActionResult> {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    const subtasks = this.getTaskSubtasks(task);
    const subtask = subtasks.find((item) => item.id === subtaskId);
    if (!subtask) {
      return {
        success: false,
        message: 'Không tìm thấy nhiệm vụ con.'
      };
    }

    const nextDone = !subtask.done;
    const now = Date.now();

    const result = this.applyTaskAction(
      task,
      (current) =>
        this.withSubtaskRollup({
          ...current,
          subtasks: subtasks.map((item) =>
            item.id === subtaskId
              ? {
                  ...item,
                  done: nextDone,
                  progress: nextDone ? 100 : 0,
                  updatedAt: now,
                  completedAt: nextDone ? now : undefined
                }
              : item
          )
        }),
      'subtask_toggle',
      subtask.done ? 'Hoàn thành' : 'Chưa hoàn thành',
      nextDone ? 'Hoàn thành' : 'Chưa hoàn thành'
    );

    if (result.success) {
      return await this.persistSubtaskMutation(
        this.taskApi.updateSubtask(taskId, subtaskId, {
          progress: nextDone ? 100 : 0,
          done: nextDone
        })
      );
    }

    return result;
  }

  async deleteSubtask(taskId: EntityId, subtaskId: EntityId): Promise<TaskActionResult> {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    const subtasks = this.getTaskSubtasks(task);
    const subtask = subtasks.find((item) => item.id === subtaskId);
    if (!subtask) {
      return {
        success: false,
        message: 'Không tìm thấy nhiệm vụ con.'
      };
    }

    const result = this.applyTaskAction(
      task,
      (current) =>
        this.withSubtaskRollup({
          ...current,
          subtasks: subtasks
            .filter((item) => item.id !== subtaskId)
            .map((item, index) => ({ ...item, order: index + 1 }))
        }),
      'subtask_delete',
      subtask.title,
      'Đã xóa'
    );

    if (result.success) {
      return await this.persistSubtaskMutation(this.taskApi.deleteSubtask(taskId, subtaskId));
    }

    return result;
  }

  completeTask(taskId: EntityId, note: string) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    if (!canTransitionTaskStatus(task.statusId, TASK_STATUS_IDS.HOAN_THANH)) {
      return {
        success: false,
        message: `Không thể chuyển từ "${getTaskStatusLabel(task.statusId)}" sang "${getTaskStatusLabel(TASK_STATUS_IDS.HOAN_THANH)}".`
      };
    }

    const result = this.applyTaskAction(
      task,
      (current) => ({
        ...current,
        statusId: TASK_STATUS_IDS.HOAN_THANH,
        progress: 100,
        processingNotes: note.trim() ? [`Hoàn thành: ${note.trim()}`, ...(current.processingNotes ?? [])] : current.processingNotes
      }),
      'complete_task',
      getTaskStatusLabel(task.statusId),
      getTaskStatusLabel(TASK_STATUS_IDS.HOAN_THANH)
    );
    return result;
  }

  confirmCompletion(taskId: EntityId, note: string) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    if (task.statusId !== TASK_STATUS_IDS.HOAN_THANH) {
      return {
        success: false,
        message: 'Chỉ xác nhận hoàn thành khi công việc đã ở trạng thái Hoàn thành.'
      };
    }

    if (!this.canReviewTask(task)) {
      return {
        success: false,
        message: 'Chỉ người giao việc hoặc tài khoản có quyền đặc biệt mới được xác nhận hoàn thành.'
      };
    }

    const result = this.applyTaskAction(
      task,
      (current) => ({
        ...current,
        statusId: TASK_STATUS_IDS.DONG,
        progress: 100,
        processingNotes: note.trim() ? [`Xác nhận hoàn thành: ${note.trim()}`, ...(current.processingNotes ?? [])] : current.processingNotes
      }),
      'confirm_completion',
      getTaskStatusLabel(task.statusId),
      getTaskStatusLabel(TASK_STATUS_IDS.DONG)
    );
    return result;
  }

  cancelTask(taskId: EntityId, reason: string) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    if (!canTransitionTaskStatus(task.statusId, TASK_STATUS_IDS.HUY)) {
      return {
        success: false,
        message: `Không thể chuyển từ "${getTaskStatusLabel(task.statusId)}" sang "${getTaskStatusLabel(TASK_STATUS_IDS.HUY)}".`
      };
    }

    const note = reason.trim() || 'Hủy công việc.';
    const result = this.applyTaskAction(
      task,
      (current) => ({
        ...current,
        statusId: TASK_STATUS_IDS.HUY,
        processingNotes: [`Hủy: ${note}`, ...(current.processingNotes ?? [])]
      }),
      'cancel_task',
      getTaskStatusLabel(task.statusId),
      note
    );

    return result;
  }

  addTaskFeedback(taskId: EntityId, body: string) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    const note = body.trim();
    if (!note) {
      return {
        success: false,
        message: 'Cần nhập nội dung phản hồi.'
      };
    }

    const result = this.applyTaskAction(
      task,
      (current) => ({
        ...current,
        processingNotes: [note, ...(current.processingNotes ?? [])]
      }),
      'comment_added',
      undefined,
      note
    );

    if (result.success) {
      this.persistTaskMutation(
        this.taskApi
        .addComment(taskId, {
          content: note
        })
      );
    }

    return result;
  }

  duplicateTask(taskId: EntityId) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    return this.duplicatePersistedTask(task, {
      title: `${task.title} (bản sao)`,
      actionType: 'duplicate_task'
    });
  }

  createSimilarTask(taskId: EntityId) {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    return this.duplicatePersistedTask(task, {
      title: `Tương tự - ${task.title}`,
      actionType: 'create_similar_task',
      resetPeople: true,
      resetAttachments: true
    });
  }

  async updateTask(updatedTask: Task): Promise<TaskActionResult> {
    const currentTask = this.getById(updatedTask.id);

    if (!currentTask) {
      return {
        success: false,
        message: 'Không tìm thấy công việc để cập nhật.'
      };
    }

    if (!this.authService.canEditTask(currentTask)) {
      return {
        success: false,
        message: 'Bạn không có quyền sửa công việc của bộ phận khác.'
      };
    }

    const rollbackTasks = this.tasks();
    const rollbackActivities = this.activities();
    const normalizedUpdate = this.normalizeEditableTask(updatedTask);
    this.mutationError.set(null);

    try {
      await this.taskApi.updateTask(updatedTask.id, this.toUpdateTaskRequest(normalizedUpdate));

      const persistedTask = await this.taskApi
        .getTask(updatedTask.id)
        .then((task) => this.normalizeTask(task))
        .catch(() => normalizedUpdate);

      this.tasks.update((tasks) => tasks.map((task) => (task.id === persistedTask.id ? persistedTask : task)));
      this.recordTaskUpdateActivities(currentTask, persistedTask);

      return {
        success: true,
        task: persistedTask
      };
    } catch {
      this.tasks.set(rollbackTasks);
      this.activities.set(rollbackActivities);
      this.mutationError.set('KhÃ´ng thá»ƒ lÆ°u thay Ä‘á»•i cÃ´ng viá»‡c. Tráº¡ng thÃ¡i Ä‘Ã£ Ä‘Æ°á»£c giá»¯ nguyÃªn.');

      return {
        success: false,
        message: 'KhÃ´ng thá»ƒ lÆ°u thay Ä‘á»•i cÃ´ng viá»‡c. Vui lÃ²ng kiá»ƒm tra API hoáº·c thá»­ láº¡i.'
      };
    }
  }

  async archiveTask(taskId: EntityId, reason?: string): Promise<TaskActionResult> {
    const task = this.getById(taskId);

    if (!task) {
      return this.notFoundResult();
    }

    if (!this.authService.canEditTask(task)) {
      return {
        success: false,
        message: 'Ban khong co quyen luu tru cong viec cua bo phan khac.'
      };
    }

    const rollbackTasks = this.tasks();
    const rollbackActivities = this.activities();
    this.mutationError.set(null);

    try {
      await this.taskApi.archiveTask(taskId, { reason: reason?.trim() || undefined });

      this.tasks.update((tasks) => tasks.filter((item) => item.id !== taskId));
      this.recordActivity(taskId, 'task_archive', undefined, reason?.trim());

      return {
        success: true,
        task: {
          ...task,
          archivedAt: new Date(),
          archiveReason: reason?.trim() || undefined,
          updatedAt: new Date()
        }
      };
    } catch {
      this.tasks.set(rollbackTasks);
      this.activities.set(rollbackActivities);
      this.mutationError.set('Khong the luu tru cong viec. Trang thai da duoc giu nguyen.');

      return {
        success: false,
        message: 'Khong the luu tru cong viec. Vui long kiem tra API hoac thu lai.'
      };
    }
  }

  private normalizeEditableTask(updatedTask: Task): Task {
    return {
      ...updatedTask,
      collaboratorIds: [...(updatedTask.collaboratorIds ?? [])],
      watcherIds: [...(updatedTask.watcherIds ?? [])],
      attachmentNames: [...(updatedTask.attachmentNames ?? [])],
      tags: [...(updatedTask.tags ?? [])],
      processingNotes: [...(updatedTask.processingNotes ?? [])],
      extensionRequests: [...(updatedTask.extensionRequests ?? [])],
      subtasks: this.cloneSubtasks(updatedTask.subtasks),
      subtaskProgressAutoSync: updatedTask.subtaskProgressAutoSync ?? true,
      parentCompletionSuggested: updatedTask.parentCompletionSuggested,
      updatedAt: updatedTask.updatedAt ?? new Date()
    };
  }

  private toUpdateTaskRequest(task: Task): UpdateTaskRequest {
    return {
      title: task.title.trim(),
      description: task.description?.trim(),
      taskType: task.taskType,
      projectId: task.projectId,
      parentTaskId: task.parentTaskId,
      departmentId: task.departmentId,
      assigneeId: task.assigneeId,
      statusId: task.statusId,
      priorityId: task.priorityId,
      startDate: this.toApiDate(task.startDate),
      dueDate: this.toApiDate(task.dueDate),
      progress: this.normalizeProgress(task.progress),
      estimatedHours: task.estimatedHours,
      actualHours: task.actualHours,
      source: task.source,
      urgencyLevel: task.urgencyLevel,
      securityLevel: task.securityLevel,
      collaboratorIds: task.collaboratorIds ?? [],
      watcherIds: task.watcherIds ?? [],
      tags: task.tags ?? [],
      confirmCompleteSubtasks: task.confirmCompleteSubtasks ?? false
    };
  }

  replaceAll(tasks: Task[]) {
    this.tasks.set(tasks.map((task) => ({ ...task })));
  }

  private applyTaskAction(
    task: Task,
    updater: (task: Task) => Task,
    actionType: string,
    oldValue?: string,
    newValue?: string
  ): TaskActionResult {
    if (!this.authService.canEditTask(task)) {
      return {
        success: false,
        message: 'Bạn không có quyền thao tác công việc của bộ phận khác.'
      };
    }

    const updatedTask = {
      ...updater({
        ...task,
        collaboratorIds: [...(task.collaboratorIds ?? [])],
        watcherIds: [...(task.watcherIds ?? [])],
        attachmentNames: [...(task.attachmentNames ?? [])],
        tags: [...(task.tags ?? [])],
        processingNotes: [...(task.processingNotes ?? [])],
        extensionRequests: [...(task.extensionRequests ?? [])],
        subtasks: this.cloneSubtasks(task.subtasks)
      }),
      updatedAt: new Date()
    };

    const rollbackTasks = this.tasks();
    const rollbackActivities = this.activities();

    this.pendingTaskRollback = { tasks: rollbackTasks, activities: rollbackActivities };
    this.tasks.update((tasks) => tasks.map((item) => (item.id === task.id ? updatedTask : item)));
    this.recordActivity(task.id, actionType, oldValue, newValue);

    if (task.statusId !== updatedTask.statusId && updatedTask.statusId) {
      this.persistTaskMutation(
        this.taskApi
        .updateStatus(task.id, {
          statusId: updatedTask.statusId,
          note: newValue
        }),
        rollbackTasks,
        rollbackActivities
      );
    }

    return {
      success: true,
      task: updatedTask
    };
  }

  private async duplicatePersistedTask(
    task: Task,
    options: {
      title: string;
      actionType: string;
      resetPeople?: boolean;
      resetAttachments?: boolean;
    }
  ): Promise<TaskActionResult> {
    if (!this.authService.canEditTask(task)) {
      return {
        success: false,
        message: 'Bạn không có quyền sao chép công việc của bộ phận khác.'
      };
    }

    const rollbackTasks = this.tasks();
    const rollbackActivities = this.activities();
    const payload: DuplicateTaskRequest = {
      title: options.title,
      resetPeople: options.resetPeople ?? false,
      resetAttachments: options.resetAttachments ?? false
    };
    this.mutationError.set(null);

    try {
      const response = await this.taskApi.duplicateTask(task.id, payload);
      const persistedTask = this.normalizeTask(response.task);

      this.tasks.update((tasks) => [persistedTask, ...tasks.filter((item) => item.id !== persistedTask.id)]);
      this.recordActivity(task.id, options.actionType, task.code, persistedTask.code);
      this.recordActivity(persistedTask.id, 'CREATE_TASK', undefined, persistedTask.title);

      return {
        success: true,
        task: persistedTask
      };
    } catch {
      this.tasks.set(rollbackTasks);
      this.activities.set(rollbackActivities);
      this.mutationError.set('Khong the sao chep cong viec. Trang thai da duoc giu nguyen.');

      return {
        success: false,
        message: 'Khong the sao chep cong viec. Vui long kiem tra API hoac thu lai.'
      };
    }
  }

  private withSubtaskRollup(task: Task): Task {
    const subtasks = task.subtasks ?? [];
    const allSubtasksDone = !!subtasks.length && subtasks.every((subtask) => subtask.done);
    const shouldSyncProgress = task.subtaskProgressAutoSync ?? true;
    const progress = shouldSyncProgress && subtasks.length ? this.calculateSubtaskProgress(subtasks) : task.progress;
    const suggestionNote = 'Tất cả nhiệm vụ con đã hoàn thành. Hệ thống gợi ý hoàn thành công việc hiện tại.';
    const shouldSuggestParentCompletion =
      allSubtasksDone &&
      task.statusId !== TASK_STATUS_IDS.HOAN_THANH &&
      task.statusId !== TASK_STATUS_IDS.DONG &&
      task.statusId !== TASK_STATUS_IDS.HUY;

    return {
      ...task,
      progress,
      parentCompletionSuggested: shouldSuggestParentCompletion,
      processingNotes:
        shouldSuggestParentCompletion && !(task.processingNotes ?? []).includes(suggestionNote)
          ? [suggestionNote, ...(task.processingNotes ?? [])]
          : task.processingNotes
    };
  }

  private getTaskSubtasks(task: Task) {
    return this.cloneSubtasks(task.subtasks);
  }

  private getSubtaskActivityChange(
    previous: SubTask,
    next: Pick<SubTask, 'title' | 'assigneeId' | 'dueDate' | 'progress'>
  ) {
    if (previous.title !== next.title) {
      return {
        oldValue: `Tiêu đề: ${previous.title}`,
        newValue: `Tiêu đề: ${next.title}`
      };
    }

    if ((previous.assigneeId ?? null) !== (next.assigneeId ?? null)) {
      return {
        oldValue: `Người xử lý: ${this.resolveActivityUserLabel(previous.assigneeId)}`,
        newValue: `Người xử lý: ${this.resolveActivityUserLabel(next.assigneeId)}`
      };
    }

    if (this.getTime(previous.dueDate) !== this.getTime(next.dueDate)) {
      return {
        oldValue: `Deadline: ${previous.dueDate ? this.formatDate(previous.dueDate) : 'Chưa có hạn'}`,
        newValue: `Deadline: ${next.dueDate ? this.formatDate(next.dueDate) : 'Chưa có hạn'}`
      };
    }

    if (this.normalizeProgress(previous.progress) !== this.normalizeProgress(next.progress)) {
      return {
        oldValue: `Tiến độ: ${this.normalizeProgress(previous.progress)}%`,
        newValue: `Tiến độ: ${this.normalizeProgress(next.progress)}%`
      };
    }

    return null;
  }

  private resolveActivityUserLabel(userId?: EntityId | null) {
    if (!userId) {
      return 'Chưa chọn';
    }

    return this.formOptions().users.find((user) => user.id === userId)?.label ?? 'Người dùng';
  }

  private calculateSubtaskProgress(subtasks: SubTask[]) {
    if (!subtasks.length) {
      return 0;
    }

    const total = subtasks.reduce((sum, subtask) => sum + this.normalizeProgress(subtask.progress), 0);
    return Math.round(total / subtasks.length);
  }

  private validateSubtaskDeadline(task: Task, dueDate?: Date): TaskActionResult {
    if (!task.dueDate || !dueDate || this.authService.hasSpecialTaskPermission()) {
      return { success: true };
    }

    const parentDueDate = new Date(task.dueDate);
    const subtaskDueDate = new Date(dueDate);
    const graceDays = 2;
    const latestAllowedDate = new Date(parentDueDate);
    latestAllowedDate.setDate(parentDueDate.getDate() + graceDays);

    if (subtaskDueDate.getTime() <= latestAllowedDate.getTime()) {
      return { success: true };
    }

    return {
      success: false,
      message:
        'Deadline nhiệm vụ con không được vượt quá công việc hiện tại quá 2 ngày nếu không có quyền đặc biệt.'
    };
  }

  private normalizeProgress(value: number) {
    return Math.min(100, Math.max(0, Math.round(Number(value) || 0)));
  }

  private cloneSubtasks(subtasks?: SubTask[]) {
    return (subtasks ?? []).map((subtask) => ({ ...subtask, dueDate: subtask.dueDate ? new Date(subtask.dueDate) : undefined }));
  }

  private cloneSubtasksForTask(subtasks: SubTask[] | undefined, taskId: EntityId) {
    const now = Date.now();
    return (subtasks ?? []).map((subtask, index) => ({
      ...subtask,
      id: this.createLocalId(now + index),
      taskId,
      dueDate: subtask.dueDate ? new Date(subtask.dueDate) : undefined,
      createdAt: now,
      updatedAt: now
    }));
  }

  private nextLocalTaskId() {
    const numericIds = this.tasks()
      .map((task) => task.id)
      .filter((id): id is number => typeof id === 'number');

    return numericIds.length ? Math.max(...numericIds) + 1 : Date.now();
  }

  private createEmptyFormOptions(): TaskFormOptions {
    return {
      taskTypes: [],
      departments: [],
      users: [],
      priorities: [],
      urgencyLevels: [],
      securityLevels: [],
      sources: []
    };
  }

  private recordTaskUpdateActivities(previousTask: Task, updatedTask: Task) {
    const userId = this.authService.user()?.id ?? 1;
    const now = new Date();
    const nextActivities: TaskActivity[] = [];
    const pushActivity = (actionType: string, oldValue?: string, newValue?: string) => {
      nextActivities.push({
        id: Date.now() + nextActivities.length,
        taskId: updatedTask.id,
        userId,
        actionType,
        oldValue,
        newValue,
        createdAt: now
      });
    };

    if (previousTask.assigneeId !== updatedTask.assigneeId) {
      pushActivity(
        'assignee_change',
        previousTask.assigneeId ? `User ${previousTask.assigneeId}` : 'Chưa chọn',
        updatedTask.assigneeId ? `User ${updatedTask.assigneeId}` : 'Chưa chọn'
      );
    }

    if (previousTask.statusId !== updatedTask.statusId) {
      pushActivity(
        'status_change',
        previousTask.statusId ? getTaskStatusLabel(previousTask.statusId) : 'Chưa xác định',
        updatedTask.statusId ? getTaskStatusLabel(updatedTask.statusId) : 'Chưa xác định'
      );
    }

    if (previousTask.progress !== updatedTask.progress) {
      pushActivity('progress_change', `${previousTask.progress}%`, `${updatedTask.progress}%`);
    }

    if (previousTask.priorityId !== updatedTask.priorityId) {
      pushActivity(
        'priority_change',
        previousTask.priorityId ? `Mức ${previousTask.priorityId}` : 'Chưa chọn',
        updatedTask.priorityId ? `Mức ${updatedTask.priorityId}` : 'Chưa chọn'
      );
    }

    if (this.getTime(previousTask.dueDate) !== this.getTime(updatedTask.dueDate)) {
      pushActivity(
        'deadline_change',
        previousTask.dueDate ? this.formatDate(previousTask.dueDate) : 'Chưa có hạn',
        updatedTask.dueDate ? this.formatDate(updatedTask.dueDate) : 'Chưa có hạn'
      );
    }

    if (this.getListSignature(previousTask.attachmentNames) !== this.getListSignature(updatedTask.attachmentNames)) {
      pushActivity(
        'attachment_change',
        `${previousTask.attachmentNames?.length ?? 0} file`,
        `${updatedTask.attachmentNames?.length ?? 0} file`
      );
    }

    if ((previousTask.processingNotes?.length ?? 0) !== (updatedTask.processingNotes?.length ?? 0)) {
      pushActivity(
        'processing_note_change',
        `${previousTask.processingNotes?.length ?? 0} ghi chú`,
        `${updatedTask.processingNotes?.length ?? 0} ghi chú`
      );
    }

    if (!nextActivities.length) {
      return;
    }

    this.activities.update((activities) => [...nextActivities, ...activities]);
  }

  private recordActivity(taskId: EntityId, actionType: string, oldValue?: string, newValue?: string) {
    this.activities.update((activities) => [
      {
        id: Date.now() + Math.floor(Math.random() * 1000),
        taskId,
        userId: this.authService.user()?.id ?? 1,
        actionType,
        oldValue,
        newValue,
        createdAt: new Date()
      },
      ...activities
    ]);
  }

  private canReviewTask(task: Task) {
    const user = this.authService.user();
    return !!user && (this.authService.hasSpecialTaskPermission() || user.id === task.reporterId);
  }

  private notFoundResult(): TaskActionResult {
    return {
      success: false,
      message: 'Không tìm thấy công việc.'
    };
  }

  private persistTaskMutation(
    operation: Promise<unknown>,
    rollbackTasks?: Task[],
    rollbackActivities?: TaskActivity[]
  ) {
    const rollback = {
      tasks: rollbackTasks ?? this.pendingTaskRollback?.tasks ?? this.tasks(),
      activities: rollbackActivities ?? this.pendingTaskRollback?.activities ?? this.activities()
    };
    this.pendingTaskRollback = undefined;
    this.mutationError.set(null);
    void operation
      .then(() => this.loadFromApi())
      .catch(() => {
        this.tasks.set(rollback.tasks);
        this.activities.set(rollback.activities);
        this.mutationError.set('Thao tác chưa được lưu vì API từ chối hoặc mất kết nối. Trạng thái đã được hoàn tác.');
      });
  }

  private async persistSubtaskMutation(operation: Promise<TaskSubTaskMutationResponse>): Promise<TaskActionResult> {
    const rollback = {
      tasks: this.pendingTaskRollback?.tasks ?? this.tasks(),
      activities: this.pendingTaskRollback?.activities ?? this.activities()
    };
    this.pendingTaskRollback = undefined;
    this.mutationError.set(null);

    try {
      const response = await operation;
      const persistedTask = this.normalizeTask(response.task);
      this.tasks.update((tasks) => tasks.map((task) => (task.id === persistedTask.id ? persistedTask : task)));

      return {
        success: true,
        task: persistedTask
      };
    } catch {
      this.tasks.set(rollback.tasks);
      this.activities.set(rollback.activities);
      this.mutationError.set('Thao tác chưa được lưu vì API từ chối hoặc mất kết nối. Trạng thái đã được hoàn tác.');

      return {
        success: false,
        message: 'Thao tác chưa được lưu. Vui lòng kiểm tra API hoặc thử lại.'
      };
    }
  }

  private formatDate(value: Date) {
    const date = new Date(value);
    const day = String(date.getDate()).padStart(2, '0');
    const month = String(date.getMonth() + 1).padStart(2, '0');
    const year = date.getFullYear();

    return `${day}/${month}/${year}`;
  }

  private getTime(value?: Date) {
    return value ? new Date(value).getTime() : 0;
  }

  private getListSignature(value?: string[]) {
    return [...(value ?? [])].sort().join('|');
  }

  private normalizeTaskListQuery(query: TaskListQuery): TaskListQuery {
    const page = Math.max(1, Number(query.page ?? DEFAULT_TASK_LIST_QUERY.page));
    const pageSize = Math.min(100, Math.max(1, Number(query.pageSize ?? DEFAULT_TASK_LIST_QUERY.pageSize)));

    return {
      ...query,
      page,
      pageSize,
      sortBy: query.sortBy ?? DEFAULT_TASK_LIST_QUERY.sortBy,
      sortDirection: query.sortDirection ?? DEFAULT_TASK_LIST_QUERY.sortDirection,
      search: query.search?.trim() || undefined
    };
  }

  private applyTaskPage(taskPage: ApiPagedResult<Task>) {
    const items = taskPage.items.map((task) => this.normalizeTask(task));
    this.taskPage.set({ ...taskPage, items });
    this.tasks.set(items);
  }

  private normalizeTask(task: Task): Task {
    return {
      ...task,
      startDate: task.startDate ? new Date(task.startDate) : undefined,
      dueDate: task.dueDate ? new Date(task.dueDate) : undefined,
      createdAt: new Date(task.createdAt),
      updatedAt: task.updatedAt ? new Date(task.updatedAt) : undefined,
      archivedAt: task.archivedAt ? new Date(task.archivedAt) : undefined,
      extensionRequests: (task.extensionRequests ?? []).map((request) => ({
        ...request,
        requestedDueDate: new Date(request.requestedDueDate),
        requestedAt: new Date(request.requestedAt),
        reviewedAt: request.reviewedAt ? new Date(request.reviewedAt) : undefined
      })),
      subtasks: this.cloneSubtasks(task.subtasks)
    };
  }

  private toApiDate(value?: Date) {
    if (!value) {
      return null;
    }

    const date = new Date(value);
    const month = String(date.getMonth() + 1).padStart(2, '0');
    const day = String(date.getDate()).padStart(2, '0');
    return `${date.getFullYear()}-${month}-${day}`;
  }

  private toApiUuid(value?: EntityId | null) {
    return typeof value === 'string' && value.trim() ? value : undefined;
  }

  private toApiUuids(values?: EntityId[]) {
    return values?.filter((value): value is string => typeof value === 'string' && !!value.trim()) ?? [];
  }

  private createLocalId(seed = Date.now()): EntityId {
    const numericIds = this.tasks()
      .map((task) => task.id)
      .filter((id): id is number => typeof id === 'number');

    return numericIds.length ? Math.max(...numericIds, seed) + 1 : seed;
  }

  private formatLocalCode(id: EntityId) {
    return typeof id === 'number' ? String(id).padStart(4, '0') : id.slice(0, 8);
  }
}
