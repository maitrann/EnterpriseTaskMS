import { TaskAttachmentsComponent } from '../task-attachments/task-attachments.component';
import { TaskDependenciesComponent } from '../task-dependencies/task-dependencies.component';
import { TaskRiskComponent } from '../task-risk/task-risk.component';
import { TaskSuggestionsComponent } from '../task-suggestions/task-suggestions.component';
import { TaskCommentsComponent } from '../task-comments/task-comments.component';
import { AuthService } from '../../../../core/services/auth.service';
import { CommonModule } from '@angular/common';
import { Component, computed, EventEmitter, inject, Input, Output, signal, ViewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';

import {
  canTransitionTaskStatus,
  TASK_STATUS_IDS,
  getTaskStatusLabel
} from '../../../../core/constants/task-status.constants';
import { EntityId } from '../../../../core/models/common-id.model';
import { SubTask } from '../../../../core/models/subtask.model';
import { TaskComment } from '../../../../core/models/task-comment.model';
import { NO_TASK_PERMISSIONS, TaskFormOptions } from '../../../../core/models/task-form.model';
import { Task, TaskExtensionRequest } from '../../../../core/models/task.model';
import { TaskActionResult, TaskService } from '../../../../core/services/task.service';
import {
  CustomSelectComponent,
  CustomSelectOption
} from '../../../../shared/ui/custom-select/custom-select.component';
import { TaskActivityTimelineComponent } from '../task-activity-timeline/task-activity-timeline.component';
import { TaskAuditTimelineComponent } from '../task-audit-timeline/task-audit-timeline.component';

import { DialogDirective } from '../../../../shared/ui/dialog/dialog.directive';
import { ConfirmService } from '../../../../core/services/confirm.service';
import { labelClass } from '../../../../core/utils/task-label';
import { getTaskDueLabel, getTaskDueState } from '../../../../core/utils/task-due';

@Component({
  selector: 'app-task-detail-drawer',
  standalone: true,
  imports: [CommonModule, FormsModule, CustomSelectComponent, TaskActivityTimelineComponent, TaskAuditTimelineComponent, TaskCommentsComponent, TaskAttachmentsComponent, TaskDependenciesComponent, TaskRiskComponent, TaskSuggestionsComponent, DialogDirective],
  templateUrl: './task-detail-drawer.component.html',
  styleUrl: './task-detail-drawer.component.scss'
})
export class TaskDetailDrawerComponent {
  constructor(private readonly taskService: TaskService, private readonly auth: AuthService) {}

  private readonly confirm = inject(ConfirmService);
  private readonly current = signal<Task>(undefined!);
  private readonly options = signal<TaskFormOptions | null>(null);

  @Input() set task(value: Task) {
    this.current.set(value);
    this.seedMockDetails(value);
  }

  get task() {
    return this.current();
  }

  @Input({ required: true }) set formOptions(value: TaskFormOptions) { this.options.set(value); }
  get formOptions(): TaskFormOptions { return this.options()!; }

  @Output() close = new EventEmitter<void>();
  @Output() taskChanged = new EventEmitter<Task>();
  @Output() taskCreated = new EventEmitter<Task>();

  @Output() archived = new EventEmitter<void>();
  @Output() openLinked = new EventEmitter<EntityId>();
  addDependency(id: EntityId) { return this.run(this.taskService.addDependency(this.task.id, id), 'Đã thêm việc phải chờ.'); }
  removeDependency(id: EntityId) { return this.run(this.taskService.removeDependency(this.task.id, id), 'Đã bỏ việc phải chờ.'); }
  readonly labelClass = labelClass;
  readonly archivePrompt = signal(false);
  readonly busy = computed(() => this.taskService.busy());
  readonly permissions = computed(() => this.options()?.permissions ?? NO_TASK_PERMISSIONS);
  readonly canUpdate = computed(() => !!this.current()?.canUpdate);
  readonly canArchive = computed(() => this.auth.isAdmin());
  readonly subtasks = signal<SubTask[]>([]);
  readonly taskComments = signal<TaskComment[]>([]);
  readonly newSubtaskTitle = signal('');
  readonly newSubtaskAssigneeId = signal<EntityId | null>(null);
  readonly newSubtaskDueDate = signal('');
  readonly newSubtaskProgress = signal(0);
  readonly editingSubtaskId = signal<EntityId | null>(null);
  readonly editingTitle = signal('');
  readonly actionMessage = signal('');
  readonly feedbackDraft = signal('');
  readonly rejectReason = signal('');
  readonly extensionDate = signal('');
  readonly extensionReason = signal('');
  readonly transferAssigneeId = signal<EntityId | null>(null);
  readonly transferReason = signal('');
  readonly completionNote = signal('');
  readonly cancelReason = signal('');
  readonly extensionReviewNote = signal('');

  readonly progress = () => this.task.progress;
  readonly checklistLocked = () => [TASK_STATUS_IDS.DONG,TASK_STATUS_IDS.HUY].includes(this.task.statusId as 6 | 8);
  setProgressMode(autoSync: boolean) { return this.run(this.taskService.setProgressMode(this.task.id,autoSync),'Đã cập nhật chế độ đồng bộ tiến độ.'); }
  readonly canSubmitReview = () => !!this.task.parentCompletionSuggested && canTransitionTaskStatus(this.task.statusId,TASK_STATUS_IDS.CHO_PHE_DUYET);
  submitForReview() { return this.run(this.taskService.changeStatus(this.task.id,TASK_STATUS_IDS.CHO_PHE_DUYET),'Đã gửi công việc chờ phê duyệt.'); }

  @ViewChild('auditTimeline') private auditTimeline?: TaskAuditTimelineComponent;
  async refreshCommentActivities() { await this.taskService.refreshActivities(this.task.id); await this.auditTimeline?.refresh(); }
  readonly taskActivities = () => this.taskService.getActivitiesByTaskId(this.task.id);
  /** The staff list may hold only the reader, so add the people already on the task. */
  readonly knownUsers = computed(() => {
    const users = this.options()?.users ?? [];
    return [...users, ...(this.current()?.people ?? []).filter((person) => !users.some((user) => user.id === person.id))];
  });
  /** Without the assign permission a checklist item can only be taken or given back, not handed to someone else. */
  readonly ownAssigneeSelectOptions = computed(() =>
    this.assigneeSelectOptions().filter((option) => option.value === null || option.value === this.auth.user()?.id));
  canChangeAssignee(subtask: SubTask) {
    return this.permissions().canAssign || !subtask.assigneeId || subtask.assigneeId === this.auth.user()?.id;
  }
  readonly assigneeSelectOptions = computed<CustomSelectOption<EntityId | null>[]>(() => [
    { value: null, label: 'Chưa chọn' },
    ...this.knownUsers().map((user) => ({
      value: user.id,
      label: user.label,
      description: user.role
    }))
  ]);
  readonly extensionRequests = () => this.task.extensionRequests ?? [];
  readonly pendingExtensionRequest = () => this.extensionRequests().find(request => request.status === 'pending') ?? null;
  readonly parentCompletionSuggested = () => !!this.task.parentCompletionSuggested;

  /** Who could take this task over from the person who has it now. */
  readonly transferQuery = computed(() => {
    const task = this.current();
    return { taskId: task.id, departmentId: task.departmentId, taskType: task.taskType, dueDate: this.toDateInputValue(task.dueDate), excludeUserId: task.assigneeId };
  });

  readonly overviewItems = () => [
    { label: 'Mã công việc', value: this.task.code || `#${this.task.id}` },
    { label: 'Người phụ trách', value: this.resolveUserLabel(this.task.assigneeId) },
    { label: 'Dự kiến', value: `${this.task.estimatedHours ?? 0}h` },
    { label: 'Thực tế', value: `${this.task.actualHours ?? 0}h` }
  ];

  get priorityLabel() {
    switch (this.task.priorityId) {
      case 1:
        return 'Thấp';
      case 2:
        return 'Trung bình';
      case 3:
        return 'Cao';
      case 4:
        return 'Khẩn cấp';
      default:
        return 'Chưa chọn';
    }
  }

  get statusLabel() {
    return getTaskStatusLabel(this.task.statusId);
  }

  get dueStatus() {
    return getTaskDueState(this.task);
  }

  get dueLabel() {
    return getTaskDueLabel(this.task);
  }

  async addSubtask() {
    const title = this.newSubtaskTitle().trim(); if (!title) return;
    await this.run(this.taskService.createSubtask(this.task.id, { title,
      assigneeId: this.newSubtaskAssigneeId() ?? undefined,
      dueDate: this.fromDateInputValue(this.newSubtaskDueDate()), progress: this.newSubtaskProgress() }),
      'Đã thêm nhiệm vụ con.', () => { this.newSubtaskTitle.set(''); this.newSubtaskProgress.set(0); });
  }
  toggleSubtask(subtask: SubTask) { return this.run(this.taskService.toggleSubtaskDone(this.task.id, subtask.id), 'Đã cập nhật nhiệm vụ con.'); }
  async deleteSubtask(subtask: SubTask) {
    if (!(await this.confirm.ask({ title: 'Xóa nhiệm vụ con?', message: `"${subtask.title}" sẽ bị xóa khỏi công việc này và không khôi phục được.`, confirm: 'Xóa' }))) return;
    await this.run(this.taskService.deleteSubtask(this.task.id, subtask.id), 'Đã xóa nhiệm vụ con.');
  }
  /** Everything typed here and not sent yet. */
  drafts(comment: string) {
    return [comment, this.newSubtaskTitle(), this.rejectReason(), this.extensionReason(), this.transferReason(), this.completionNote(), this.cancelReason(), this.extensionReviewNote()]
      .map((text) => text.trim()).join('');
  }
  acceptTask() { return this.run(this.taskService.acceptTask(this.task.id), 'Đã nhận việc.'); }
  rejectAcceptance() { return this.run(this.taskService.rejectAcceptance(this.task.id, this.rejectReason()), 'Đã từ chối tiếp nhận.', () => this.rejectReason.set('')); }
  sendFeedback() { return this.run(this.taskService.addTaskFeedback(this.task.id, this.feedbackDraft()), 'Đã gửi phản hồi.', () => this.feedbackDraft.set('')); }
  requestExtension() {
    if (!this.extensionDate()) { this.actionMessage.set('Cần chọn hạn xử lý mới.'); return; }
    return this.run(this.taskService.requestExtension(this.task.id, new Date(`${this.extensionDate()}T00:00:00`), this.extensionReason()),
      'Đã gửi yêu cầu gia hạn.', () => this.extensionReason.set(''));
  }
  approveExtensionRequest(request: TaskExtensionRequest) { return this.run(this.taskService.approveExtensionRequest(this.task.id, request.id, this.extensionReviewNote()), 'Đã duyệt gia hạn.', () => this.extensionReviewNote.set('')); }
  rejectExtensionRequest(request: TaskExtensionRequest) { return this.run(this.taskService.rejectExtensionRequest(this.task.id, request.id, this.extensionReviewNote()), 'Đã từ chối gia hạn.', () => this.extensionReviewNote.set('')); }
  transferAssignee() {
    if (!this.transferAssigneeId()) { this.actionMessage.set('Cần chọn người xử lý mới.'); return; }
    return this.run(this.taskService.transferAssignee(this.task.id, this.transferAssigneeId()!, this.transferReason()), 'Đã chuyển người xử lý.', () => this.transferReason.set(''));
  }
  completeTask() { return this.run(this.taskService.completeTask(this.task.id, this.completionNote()), 'Đã hoàn thành công việc.', () => this.completionNote.set('')); }
  confirmCompletion() { return this.run(this.taskService.confirmCompletion(this.task.id, this.completionNote()), 'Đã đóng công việc.', () => this.completionNote.set('')); }
  reopenTask() { return this.run(this.taskService.reopenTask(this.task.id), 'Đã mở lại công việc.'); }
  cancelTask() { return this.run(this.taskService.cancelTask(this.task.id, this.cancelReason()), 'Đã hủy công việc.', () => this.cancelReason.set('')); }
  async duplicateTask() { const result = await this.run(this.taskService.duplicateTask(this.task.id), 'Đã sao chép công việc.'); if (result.task) this.taskCreated.emit(result.task); }
  async createSimilarTask() { const result = await this.run(this.taskService.createSimilarTask(this.task.id), 'Đã tạo công việc tương tự.'); if (result.task) this.taskCreated.emit(result.task); }
  async archiveTask() {
    const result = await this.taskService.archiveTask(this.task.id);
    this.actionMessage.set(result.message ?? 'Không thể lưu trữ công việc.');
    if (result.success) this.archived.emit();
  }
  private async run(operation: Promise<TaskActionResult>, message: string, clear?: () => void) {
    const result = await operation;
    this.actionMessage.set(result.message ?? (result.success ? message : 'Không thể thực hiện thao tác.'));
    if (result.success) {
      if (result.task) { this.current.set(result.task); this.subtasks.set(result.task.subtasks ?? []); this.taskChanged.emit(result.task); }
      clear?.();
      void this.auditTimeline?.refresh();
    }
    return result;
  }

  closeDrawer() {
    if (!this.busy()) this.close.emit();
  }

  canAccept() {
    return this.task.statusId === TASK_STATUS_IDS.CHO_TIEP_NHAN;
  }

  canRejectAcceptance() {
    return this.task.statusId === TASK_STATUS_IDS.CHO_TIEP_NHAN;
  }

  canComplete() {
    return !this.task.blockedByCount && canTransitionTaskStatus(this.task.statusId, TASK_STATUS_IDS.HOAN_THANH);
  }

  canConfirmCompletion() {
    return this.permissions().canClose && this.task.statusId === TASK_STATUS_IDS.HOAN_THANH;
  }

  canCancel() {
    return canTransitionTaskStatus(this.task.statusId, TASK_STATUS_IDS.HUY);
  }

  startEdit(subtask: SubTask) {
    this.editingSubtaskId.set(subtask.id);
    this.editingTitle.set(subtask.title);
  }

  async saveEdit(subtask: SubTask) {
    const nextTitle = this.editingTitle().trim();
    if (!nextTitle) {
      this.cancelEdit();
      return;
    }

    const result = await this.run(
      this.taskService.updateSubtask(this.task.id, subtask.id, { title: nextTitle }),
      'Đã cập nhật nhiệm vụ con.'
    );

    if (result.success) this.editingSubtaskId.set(null);
  }

  async updateSubtaskProgress(subtask: SubTask, value: string | number) {
    await this.run(
      this.taskService.updateSubtask(this.task.id, subtask.id, { progress: Number(value) }),
      'Đã cập nhật tiến độ nhiệm vụ con.'
    );
  }

  async updateSubtaskAssignee(subtask: SubTask, value: EntityId | null) {
    await this.run(
      this.taskService.updateSubtask(this.task.id, subtask.id, { assigneeId: value ?? undefined }),
      'Đã cập nhật người xử lý nhiệm vụ con.'
    );
  }

  async updateSubtaskDueDate(subtask: SubTask, value: string) {
    await this.run(
      this.taskService.updateSubtask(this.task.id, subtask.id, { dueDate: this.fromDateInputValue(value) }),
      'Đã cập nhật hạn nhiệm vụ con.'
    );
  }

  toInputDate(value?: Date) {
    return this.toDateInputValue(value);
  }

  cancelEdit() {
    this.editingSubtaskId.set(null);
  }

  private seedMockDetails(task: Task) {
    this.subtasks.set(this.taskService.getSubtasksByTaskId(task.id));
    this.taskComments.set([]);
    this.newSubtaskTitle.set('');
    this.newSubtaskAssigneeId.set(this.permissions().canAssign || task.assigneeId === this.auth.user()?.id ? task.assigneeId ?? null : null);
    this.newSubtaskDueDate.set(this.toDateInputValue(task.dueDate));
    this.newSubtaskProgress.set(0);
    this.editingSubtaskId.set(null);
    this.editingTitle.set('');
    this.actionMessage.set('');
    this.feedbackDraft.set('');
    this.rejectReason.set('');
    this.extensionDate.set(this.toDateInputValue(task.dueDate));
    this.extensionReason.set('');
    this.transferAssigneeId.set(task.assigneeId ?? null);
    this.transferReason.set('');
    this.completionNote.set('');
    this.cancelReason.set('');
    this.extensionReviewNote.set('');
  }

  private resolveUserLabel(userId?: EntityId) {
    if (!userId) {
      return 'Chưa chọn';
    }

    return this.knownUsers().find((user) => user.id === userId)?.label ?? String(userId).slice(0, 8);
  }

  private toDateInputValue(value?: Date) {
    if (!value) {
      return '';
    }

    const date = new Date(value);
    const year = date.getFullYear();
    const month = String(date.getMonth() + 1).padStart(2, '0');
    const day = String(date.getDate()).padStart(2, '0');

    return `${year}-${month}-${day}`;
  }

  private fromDateInputValue(value: string) {
    return value ? new Date(`${value}T00:00:00`) : undefined;
  }
}
