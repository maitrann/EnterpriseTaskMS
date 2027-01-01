import { Injectable, computed, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { UpdateTaskRequest } from '../models/task-api.model';
import { TaskListQuery } from '../models/list-page.model';
import { TaskSuggestionQuery } from '../models/task-suggestion.model';
import { TASK_STATUS_IDS, TASK_TERMINAL_STATUS_IDS } from '../constants/task-status.constants';
import { EntityId } from '../models/common-id.model';
import { CreateTaskInput } from '../models/task-form.model';
import { SubTaskInput } from '../models/subtask.model';
import { Task } from '../models/task.model';
import { TaskApiClient } from './task-api.client';
import { TaskStateStore } from './task-state.store';

export type TaskActionResult = { success: boolean; message?: string; task?: Task; };

@Injectable({ providedIn: 'root' })
export class TaskService {
  private readonly taskApi = inject(TaskApiClient);
  private readonly taskState = inject(TaskStateStore);
  readonly tasks = this.taskState.tasks;
  readonly activities = this.taskState.activities;
  readonly formOptions = this.taskState.formOptions;
  readonly mutationError = signal<string | null>(null);
  readonly loadError = signal('');
  readonly busy = signal(false);
  readonly listRevision = signal(0);
  async refreshActivities(id: EntityId) {
    try {
      const rows = await this.taskApi.getActivities(id);
      this.activities.update(items => [...items.filter(item => item.taskId !== id), ...rows].sort((a,b)=>new Date(b.createdAt).getTime()-new Date(a.createdAt).getTime()).slice(0,200));
    } catch { /* A confirmed comment remains confirmed if the separate timeline read fails. */ }
  }
  /** background: nobody is waiting for it, so no loading bar. */
  getPage(query: TaskListQuery, background = false) { return this.taskApi.getPage(query, background); }
  getDependencies(id: EntityId) { return this.taskApi.getDependencies(id); }
  getRisk(id: EntityId) { return this.taskApi.getRisk(id); }
  getSimilar(text: string, mode: 'duplicate' | 'typing') { return this.taskApi.getSimilar(text.slice(0, 300), mode); }
  getSuggestions(query: TaskSuggestionQuery) { return this.taskApi.getSuggestions(query); }
  addDependency(id: EntityId, dependsOnId: EntityId) {
    return this.command(id, () => this.taskApi.addDependency(id, dependsOnId), false, true,
      'Không thêm được: hai việc sẽ chờ lẫn nhau, hoặc công việc này đã kết thúc.');
  }
  removeDependency(id: EntityId, dependsOnId: EntityId) { return this.command(id, () => this.taskApi.removeDependency(id, dependsOnId)); }
  cachePage(items: Task[]) {
    // Keep a bounded cache for drawer/edit access; it is not the board result set.
    this.tasks.set(items);
  }
  private readonly savingTaskIds = new Set<EntityId>();
  readonly activeTasks = computed(() => this.tasks().filter(t => !TASK_TERMINAL_STATUS_IDS.includes(t.statusId ?? -1)));
  constructor() { void this.loadFromApi(); }

  async loadFromApi() {
    this.loadError.set('');
    try {
      const snapshot = await this.taskApi.loadSnapshot();
      this.tasks.set(snapshot.tasks);
      this.activities.set(snapshot.activities.map(a => ({ ...a, createdAt: new Date(a.createdAt) })));
      this.formOptions.set(snapshot.formOptions);
    } catch { this.loadError.set('Không thể tải danh mục và hoạt động công việc từ máy chủ.'); }
  }
  getAll() { return this.tasks(); }
  getById(id: EntityId) { return this.tasks().find(t => t.id === id) ?? null; }
  getActivitiesByTaskId(id: EntityId) { return this.activities().filter(a => a.taskId === id); }
  getSubtasksByTaskId(id: EntityId) { return (this.getById(id)?.subtasks ?? []).map(s => ({ ...s })); }
  getParentTaskOptions(current?: EntityId) { return this.tasks().filter(t => t.id !== current).map(t => ({ value: t.id, label: `${t.code} - ${t.title}` })); }
  async loadTaskDetail(id: EntityId) {
    const task = await this.taskApi.getTask(id);
    this.store(task);
    try {
      const entries=await this.taskApi.getActivities(id);
      this.activities.update(old=>[...old.filter(item=>item.taskId!==id),...entries]
        .sort((a,b)=>new Date(b.createdAt).getTime()-new Date(a.createdAt).getTime()).slice(0,200));
    } catch { /* Detail remains valid if its separately bounded timeline is unavailable. */ }
    return task;
  }
  private store(task: Task) {
    this.tasks.update(tasks => tasks.some(t => t.id === task.id)
      ? tasks.map(t => t.id === task.id ? task : t) : [task, ...tasks]);
  }
  private async command(id: EntityId | null, operation: () => Promise<void | { id: string }>, createsTask = false, refresh = true,
    conflict = 'Thao tác xung đột với dữ liệu hiện tại. Hãy tải lại công việc và kiểm tra.'): Promise<TaskActionResult> {
    if (this.busy()) return { success: false, message: 'Đang xử lý. Vui lòng chờ.' };
    if (id !== null && (typeof id !== 'string' || !/^[0-9a-f-]{36}$/i.test(id)))
      return { success: false, message: 'Dữ liệu mẫu chưa thể lưu. Hãy tải lại công việc từ máy chủ.' };
    this.busy.set(true); this.mutationError.set(null);
    try {
      const receipt = await operation();
      this.listRevision.update(value => value + 1);
      if (!refresh) return { success: true };
      const taskId = id === null || createsTask ? receipt?.id ?? id : id;
      if (taskId !== null) {
        try {
          const task = await this.loadTaskDetail(taskId);
          return { success: true, task };
        } catch {
          return { success: true, message: 'Đã lưu thao tác, nhưng chưa tải lại được dữ liệu. Vui lòng tải lại trang.' };
        }
      }
      return { success: true };
    } catch (error) {
      const message = error instanceof HttpErrorResponse && error.status === 403
        ? 'Bạn không có quyền thực hiện thao tác này.'
        : error instanceof HttpErrorResponse && error.status === 409
          ? conflict
          : 'Chưa xác nhận được thao tác. Hãy kiểm tra dữ liệu, kết nối và thử lại.';
      this.mutationError.set(message); return { success: false, message };
    } finally { this.busy.set(false); }
  }
  createTask(input: CreateTaskInput): Promise<TaskActionResult> {
    const { files: _, ...task } = input;
    return this.command(null, () => this.taskApi.createTask({ ...task,
      startDate: this.toApiDate(input.startDate), dueDate: this.toApiDate(input.dueDate) }));
  }
  changeStatus(id: EntityId, statusId: number, note?: string) { return this.command(id, () => this.taskApi.updateStatus(id, { statusId, note })); }
  /** day: yyyy-MM-dd. */
  setDueDate(id: EntityId, day: string, revision: number) {
    return this.command(id, () => this.taskApi.setDueDate(id, { dueDate: day, expectedRevision: revision }), false, true,
      'Không chuyển được hạn: công việc vừa được người khác sửa, đã kết thúc, hoặc có nhiệm vụ con hạn muộn hơn ngày này.');
  }
  acceptTask(id: EntityId) { return this.changeStatus(id, TASK_STATUS_IDS.DANG_XU_LY); }
  rejectAcceptance(id: EntityId, reason: string) { return this.changeStatus(id, TASK_STATUS_IDS.TAM_DUNG, reason); }
  completeTask(id: EntityId, note: string) { return this.changeStatus(id, TASK_STATUS_IDS.HOAN_THANH, note); }
  confirmCompletion(id: EntityId, note: string) { return this.changeStatus(id, TASK_STATUS_IDS.DONG, note); }
  reopenTask(id: EntityId) { return this.changeStatus(id, TASK_STATUS_IDS.DANG_XU_LY, 'Mở lại công việc.'); }
  cancelTask(id: EntityId, reason: string) { return this.changeStatus(id, TASK_STATUS_IDS.HUY, reason); }
  transferAssignee(id: EntityId, assigneeId: EntityId, reason: string) { return this.command(id, () => this.taskApi.transferAssignee(id, { assigneeId, reason })); }
  addTaskFeedback(id: EntityId, body: string) { return this.command(id, () => this.taskApi.addComment(id, { content: body.trim() })); }
  requestExtension(id: EntityId, dueDate: Date, reason: string) { return this.command(id, () => this.taskApi.requestExtension(id, { requestedDueDate: this.toApiDate(dueDate), reason })); }
  approveExtensionRequest(id: EntityId, requestId: EntityId, reviewNote: string) { return this.command(id, () => this.taskApi.reviewExtension(id, requestId, { approved: true, reviewNote })); }
  rejectExtensionRequest(id: EntityId, requestId: EntityId, reviewNote: string) { return this.command(id, () => this.taskApi.reviewExtension(id, requestId, { approved: false, reviewNote })); }
  createSubtask(id: EntityId, input: SubTaskInput) { return this.command(id, () => this.taskApi.createSubtask(id, { ...input, dueDate: this.toApiDate(input.dueDate) })); }
  updateSubtask(id: EntityId, subtaskId: EntityId, changes: Partial<SubTaskInput>) {
    return this.command(id, () => this.taskApi.updateSubtask(id, subtaskId, { ...changes,
      dueDate: changes.dueDate ? this.toApiDate(changes.dueDate) : undefined,
      clearAssignee: Object.hasOwn(changes,'assigneeId') && changes.assigneeId == null,
      clearDueDate: Object.hasOwn(changes,'dueDate') && changes.dueDate == null }));
  }
  setProgressMode(id: EntityId, autoSync: boolean) {
    const task=this.getById(id);
    if(!task) return Promise.resolve({success:false,message:'Không tìm thấy công việc để cập nhật.'});
    return this.command(id, () => this.taskApi.setProgressMode(id,{autoSync,expectedRevision:task.revision ?? 0}));
  }
  toggleSubtaskDone(id: EntityId, subtaskId: EntityId) {
    const done = !this.getSubtasksByTaskId(id).find(s => s.id === subtaskId)?.done;
    return this.command(id, () => this.taskApi.updateSubtask(id, subtaskId, { done, progress: done ? 100 : 0 }));
  }
  deleteSubtask(id: EntityId, subtaskId: EntityId) { return this.command(id, () => this.taskApi.deleteSubtask(id, subtaskId)); }
  duplicateTask(id: EntityId) { return this.command(id, () => this.taskApi.duplicateTask(id, { resetPeople: false, resetAttachments: true }), true); }
  createSimilarTask(id: EntityId) { return this.command(id, () => this.taskApi.duplicateTask(id, { resetPeople: true, resetAttachments: true }), true); }
  async archiveTask(id: EntityId) {
    const result = await this.command(id, () => this.taskApi.archiveTask(id), false, false);
    if (result.success) this.tasks.update(tasks => tasks.filter(t => t.id !== id));
    return { ...result, message: result.success ? 'Đã lưu trữ công việc.' : result.message };
  }
  async updateTask(updatedTask: Task): Promise<TaskActionResult> {
    if (this.busy()) return { success: false, message: 'Đang xử lý. Vui lòng chờ.' };
    const currentTask = this.getById(updatedTask.id);

    if (!currentTask) {
      return {
        success: false,
        message: 'Không tìm thấy công việc để cập nhật.'
      };
    }

    if (!currentTask.canEdit) {
      return {
        success: false,
        message: 'Bạn không có quyền sửa công việc này.'
      };
    }

    if (this.savingTaskIds.has(updatedTask.id)) {
      return { success: false, message: 'Công việc đang được lưu. Vui lòng chờ.' };
    }
    const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
    const ids = [updatedTask.id, updatedTask.projectId, updatedTask.parentTaskId, updatedTask.assigneeId,
      ...(updatedTask.collaboratorIds ?? []), ...(updatedTask.watcherIds ?? [])].filter(id => id != null);
    if (ids.some(id => typeof id !== 'string' || !uuid.test(id))) {
      return { success: false, message: 'Dữ liệu mẫu chưa thể lưu vào API. Hãy tải lại công việc từ máy chủ.' };
    }
    if (!updatedTask.title.trim() || !updatedTask.statusId) {
      return { success: false, message: 'Cần nhập tên công việc và chọn trạng thái.' };
    }
    const payload: UpdateTaskRequest = {
      expectedRevision: currentTask.revision ?? 0, title: updatedTask.title.trim(), description: updatedTask.description ?? null,
      taskType: updatedTask.taskType ?? null, projectId: updatedTask.projectId ?? null,
      parentTaskId: updatedTask.parentTaskId ?? null, departmentId: updatedTask.departmentId ?? null,
      assigneeId: updatedTask.assigneeId ?? null, statusId: updatedTask.statusId,
      priorityId: updatedTask.priorityId ?? null, startDate: this.toApiDate(updatedTask.startDate),
      dueDate: this.toApiDate(updatedTask.dueDate), progress: updatedTask.progress,
      estimatedHours: updatedTask.estimatedHours ?? null, actualHours: updatedTask.actualHours ?? null,
      source: updatedTask.source ?? null, urgencyLevel: updatedTask.urgencyLevel ?? null,
      securityLevel: updatedTask.securityLevel ?? null,
      collaboratorIds: [...(updatedTask.collaboratorIds ?? [])], watcherIds: [...(updatedTask.watcherIds ?? [])],
      tags: [...(updatedTask.tags ?? [])]
    };
    this.savingTaskIds.add(updatedTask.id);
    this.busy.set(true);
    this.mutationError.set(null);
    try {
      await this.taskApi.updateTask(updatedTask.id, payload);
      this.listRevision.update(value => value + 1);
      // PUT is confirmed. Preserve read-only collections if the subsequent GET fails.
      let savedTask: Task = { ...currentTask, ...updatedTask, title: payload.title,
        attachmentNames: currentTask.attachmentNames, processingNotes: currentTask.processingNotes,
        subtasks: currentTask.subtasks, extensionRequests: currentTask.extensionRequests,
        subtaskProgressAutoSync: currentTask.subtaskProgressAutoSync,
        parentCompletionSuggested: currentTask.parentCompletionSuggested };
      let message: string | undefined;
      try { savedTask = await this.taskApi.getTask(updatedTask.id); }
      catch { message = 'Đã lưu thay đổi, nhưng chưa tải lại được dữ liệu. Vui lòng tải lại trang để kiểm tra.'; }
      this.tasks.update(tasks => tasks.map(task => task.id === savedTask.id ? savedTask : task));
      return { success: true, task: savedTask, message };
    } catch (error) {
      const message = error instanceof HttpErrorResponse && error.status === 403
        ? 'Bạn không có quyền lưu thay đổi này.'
        : error instanceof HttpErrorResponse && error.status === 409
          ? 'Không thể lưu vì trạng thái công việc đã thay đổi. Hãy tải lại và kiểm tra.'
          : 'Chưa xác nhận được việc lưu thay đổi. Hãy kiểm tra dữ liệu, kết nối và thử lại.';
      this.mutationError.set(message);
      return { success: false, message };
    } finally { this.savingTaskIds.delete(updatedTask.id); this.busy.set(false); }
  }

  private toApiDate(value?: Date) {
    if (!value) return null;
    const date = new Date(value);
    return `${date.getFullYear()}-${String(date.getMonth()+1).padStart(2,'0')}-${String(date.getDate()).padStart(2,'0')}`;
  }
}
