import { CommonModule } from '@angular/common';
import { Component, EventEmitter, Input, Output, computed, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import {
  canTransitionTaskStatus,
  getAllowedNextStatusIds,
  getAllowedStatusOptions,
  getTaskStatusLabel,
  TASK_COMPLETED_STATUS_IDS,
  TASK_STATUS_OPTIONS
} from '../../../../core/constants/task-status.constants';
import { EntityId } from '../../../../core/models/common-id.model';
import { TaskSuggestionsComponent } from '../task-suggestions/task-suggestions.component';
import { TaskSuggestionQuery } from '../../../../core/models/task-suggestion.model';
import { isTaskFinished } from '../../../../core/utils/task-due';
import { memberOptions } from '../task-member-options';
import { TaskFormOptions, TaskMemberOption } from '../../../../core/models/task-form.model';
import { Task } from '../../../../core/models/task.model';
import { DialogDirective } from '../../../../shared/ui/dialog/dialog.directive';
import {
  CustomSelectComponent,
  CustomSelectOption
} from '../../../../shared/ui/custom-select/custom-select.component';

@Component({
  selector: 'app-task-edit-modal',
  standalone: true,
  imports: [CommonModule, FormsModule, CustomSelectComponent, DialogDirective, TaskSuggestionsComponent],
  templateUrl: './task-edit-modal.component.html',
  styleUrl: './task-edit-modal.component.scss'
})
export class TaskEditModalComponent {
  private _task!: Task;

  @Input({ required: true }) formOptions!: TaskFormOptions;
  @Input() projectOptions: Array<{ value: EntityId; label: string }> = [];
  @Input() canManageClosedTasks = false;
  @Input() canCloseTasks = true;
  @Input() saving = false;
  @Input() saveError = '';

  @Input({ required: true }) set task(value: Task) {
    this._task = {
      ...value,
      collaboratorIds: [...(value.collaboratorIds ?? [])],
      watcherIds: [...(value.watcherIds ?? [])],
      attachmentNames: [...(value.attachmentNames ?? [])],
      tags: [...(value.tags ?? [])],
      processingNotes: [...(value.processingNotes ?? [])]
    };
    this.originalStatusId.set(value.statusId);
    this.originalDepartmentId.set(value.departmentId);
    this.tagDraft.set('');
  }

  get task() {
    return this._task;
  }

  @Output() save = new EventEmitter<Task>();
  @Output() close = new EventEmitter<void>();

  readonly priorities: CustomSelectOption<number>[] = [
    { value: 1, label: 'Thấp' },
    { value: 2, label: 'Trung bình' },
    { value: 3, label: 'Cao' },
    { value: 4, label: 'Khẩn cấp' }
  ];

  readonly statuses = TASK_STATUS_OPTIONS;
  readonly originalStatusId = signal<number | undefined>(undefined);
  private readonly originalDepartmentId = signal<number | undefined>(undefined);

  readonly tagDraft = signal('');

  readonly taskTypeOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Chưa chọn' },
    ...(this.formOptions?.taskTypes ?? [])
  ]);

  readonly sourceOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Chưa chọn' },
    ...(this.formOptions?.sources ?? [])
  ]);

  readonly urgencyOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Chưa chọn' },
    ...(this.formOptions?.urgencyLevels ?? [])
  ]);

  readonly securityOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Chưa chọn' },
    ...(this.formOptions?.securityLevels ?? [])
  ]);

  readonly departmentOptions = computed<CustomSelectOption[]>(() => {
    const options = (this.formOptions?.departments ?? []).map((department) => ({ value: department.id, label: department.label }));
    const current = this.originalDepartmentId();
    // Work given by another department stays there, though its reader cannot browse that department.
    const outside = current && !options.some((option) => option.value === current) ? [{ value: current, label: 'Phòng ban hiện tại' }] : [];
    return [{ value: null, label: 'Chưa chọn phòng ban' }, ...outside, ...options];
  });

  readonly projectSelectOptions = computed<CustomSelectOption[]>(() => [
    { value: null, label: 'Chưa chọn' },
    ...this.projectOptions.map((project) => ({
      value: project.value,
      label: project.label
    }))
  ]);

  /** The staff list may hold only the reader, so add the people already on the task. */
  private knownUsers(): TaskMemberOption[] {
    const users = this.formOptions?.users ?? [];
    return [...users, ...(this.task?.people ?? []).filter((person) => !users.some((user) => user.id === person.id))];
  }

  get canAssign() {
    return !!this.formOptions?.permissions?.canAssign;
  }

  readonly peopleOptions = (): CustomSelectOption[] =>
    memberOptions(this.knownUsers(), this.task?.departmentId, this.formOptions?.departments ?? []);

  readonly availableStatuses = computed(() => {
    const currentStatus = this.originalStatusId();
    const currentOption = this.statuses.find((status) => status.value === currentStatus);
    const nextOptions = getAllowedStatusOptions(currentStatus, this.canManageClosedTasks, this.canCloseTasks);

    return currentOption ? [currentOption, ...nextOptions] : nextOptions;
  });

  readonly transitionHint = computed(() => {
    const nextStatusIds = getAllowedNextStatusIds(this.originalStatusId(), this.canManageClosedTasks, this.canCloseTasks);
    if (!nextStatusIds.length) {
      return 'Trạng thái hiện tại đã ở điểm kết thúc, không còn bước chuyển tiếp tiếp theo.';
    }

    return `Có thể chuyển sang: ${nextStatusIds.map((statusId) => getTaskStatusLabel(statusId)).join(' / ')}.`;
  });

  // ngModel edits a plain draft object; re-evaluate rather than caching a computed signal.
  validationMessage() {
    if (!this.task.title?.trim()) {
      return 'Tên công việc không được để trống.';
    }

    if (!this.task.assigneeId) {
      return 'Cần chọn ít nhất 1 người xử lý chính.';
    }

    if (this.task.title.trim().length > 300) return 'Tên công việc không được dài quá 300 ký tự.';
    if (this.task.progress < 0 || this.task.progress > 100) return 'Tiến độ phải nằm trong khoảng từ 0 đến 100%.';
    if ((this.task.estimatedHours ?? 0) < 0 || (this.task.actualHours ?? 0) < 0)
      return 'Số giờ dự kiến và thực tế không được âm.';

    if (this.startDateValue && this.dueDateValue && this.dueDateValue < this.startDateValue) {
      return 'Hạn hoàn thành không được trước ngày bắt đầu.';
    }

    if (
      this.task.statusId &&
      this.originalStatusId() &&
      this.task.statusId !== this.originalStatusId() &&
      !canTransitionTaskStatus(this.originalStatusId(), this.task.statusId, this.canManageClosedTasks, this.canCloseTasks)
    ) {
      return `Không thể chuyển từ "${getTaskStatusLabel(this.originalStatusId())}" sang "${getTaskStatusLabel(this.task.statusId)}".`;
    }

    if (this.task.blockedByCount && this.task.statusId !== this.originalStatusId() && TASK_COMPLETED_STATUS_IDS.includes(this.task.statusId ?? 0))
      return `Chưa hoàn thành được: còn ${this.task.blockedByCount} việc phải xong trước.`;

    return '';
  }

  isFinished() { return isTaskFinished({ ...this.task, statusId: this.originalStatusId() }); }

  private lastQuery: TaskSuggestionQuery = {};
  /** The form edits a plain object, so the same answer must stay the same object between checks. */
  suggestionQuery() {
    const { id, departmentId, taskType, urgencyLevel } = this.task;
    const next: TaskSuggestionQuery = { taskId: id, departmentId, taskType, dueDate: this.dueDateValue, urgencyLevel };
    if (JSON.stringify(next) !== JSON.stringify(this.lastQuery)) this.lastQuery = next;
    return this.lastQuery;
  }

  get startDateValue() {
    return this.toDateInputValue(this.task.startDate);
  }

  set startDateValue(value: string) {
    this.task.startDate = this.fromDateInputValue(value);
  }

  get dueDateValue() {
    return this.toDateInputValue(this.task.dueDate);
  }

  set dueDateValue(value: string) {
    this.task.dueDate = this.fromDateInputValue(value);
  }

  get priorityLabel() {
    return this.priorities.find((priority) => priority.value === this.task.priorityId)?.label ?? 'Chưa chọn';
  }

  get statusLabel() {
    return getTaskStatusLabel(this.task.statusId);
  }

  get assigneeLabel() {
    return this.resolveUserName(this.task.assigneeId) ?? 'Chưa chọn';
  }

  addTag() {
    const value = this.tagDraft().trim();
    if (!value) {
      return;
    }

    const tags = this.task.tags ?? [];
    if (!tags.includes(value)) {
      this.task.tags = [...tags, value];
    }

    this.tagDraft.set('');
  }

  removeTag(tag: string) {
    this.task.tags = (this.task.tags ?? []).filter((item) => item !== tag);
  }

  updateStatus(value: string | number | null | Array<string | number>) {
    if (typeof value !== 'number') {
      return;
    }

    if (value === this.originalStatusId()) {
      this.task.statusId = value;
      return;
    }

    if (canTransitionTaskStatus(this.originalStatusId(), value, this.canManageClosedTasks, this.canCloseTasks)) {
      this.task.statusId = value;
    }
  }

  updatePriority(value: string | number | null | Array<string | number>) {
    this.task.priorityId = typeof value === 'number' ? value : this.task.priorityId;
  }

  updateDepartment(value: string | number | null | Array<string | number>) {
    this.task.departmentId = typeof value === 'number' ? value : undefined;
  }

  saveTask() {
    if (this.saving || this.validationMessage()) {
      return;
    }

    this.addTag();
    this.save.emit(this.task);
  }

  private resolveUserName(userId?: EntityId) {
    return this.knownUsers().find((user) => user.id === userId)?.label;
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
