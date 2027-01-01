import { CommonModule } from '@angular/common';
import { Component, EventEmitter, Input, Output, computed, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import {
  CreateTaskInput,
  TaskFormOptions,
  TaskMemberOption
} from '../../../../core/models/task-form.model';
import { EntityId } from '../../../../core/models/common-id.model';
import {
  CustomSelectComponent,
  CustomSelectOption
} from '../../../../shared/ui/custom-select/custom-select.component';
import { FilePickerComponent } from '../../../../shared/ui/file-picker/file-picker.component';
import { DialogDirective } from '../../../../shared/ui/dialog/dialog.directive';
import { TaskTemplate } from '../../../../core/services/task-template.service';
import { parseQuickTask } from '../../../../core/utils/quick-task';
import { SimilarTasksComponent } from '../similar-tasks/similar-tasks.component';
import { TaskSuggestionsComponent } from '../task-suggestions/task-suggestions.component';
import { memberOptions } from '../task-member-options';

type TaskDraft = {
  title: string;
  description: string;
  taskType: string;
  departmentId: number | null;
  assigneeId: EntityId | null;
  collaboratorIds: EntityId[];
  watcherIds: EntityId[];
  startDate: string;
  dueDate: string;
  priorityId: number;
  urgencyLevel: string;
  securityLevel: string;
  estimatedHours: number | null;
  tags: string[];
  projectId: EntityId | null;
  source: string;
};

@Component({
  selector: 'app-task-create-modal',
  standalone: true,
  imports: [CommonModule, FormsModule, CustomSelectComponent, DialogDirective, FilePickerComponent, TaskSuggestionsComponent, SimilarTasksComponent],
  templateUrl: './task-create-modal.component.html',
  styleUrl: './task-create-modal.component.scss'
})
export class TaskCreateModalComponent {
  @Input({ required: true }) taskCode!: string;
  private readonly options = signal<TaskFormOptions | null>(null);
  @Input({ required: true }) set formOptions(value: TaskFormOptions) { this.options.set(value); }
  get formOptions(): TaskFormOptions { return this.options()!; }
  @Input() saving = false;
  @Input() saveError = '';
  @Input() projectOptions: Array<{ value: EntityId; label: string }> = [];

  @Input() templates: TaskTemplate[] = [];
  readonly templateId = signal<string | null>(null);

  @Output() close = new EventEmitter<void>();
  @Output() create = new EventEmitter<CreateTaskInput>();

  readonly draft = signal<TaskDraft>({
    title: '',
    description: '',
    taskType: '',
    departmentId: null,
    assigneeId: null,
    collaboratorIds: [],
    watcherIds: [],
    startDate: '',
    dueDate: '',
    priorityId: 2,
    urgencyLevel: '',
    securityLevel: '',
    estimatedHours: null,
    tags: [],
    projectId: null,
    source: ''
  });

  readonly noteFields = {
    tag: signal('')
  };

  readonly files = signal<File[]>([]);
  /** Files have no content for the comparison that notices unsaved input, so their names stand for them. */
  readonly fileNames = computed(() => this.files().map((file) => file.name));

  readonly validationMessage = computed(() => {
    const draft = this.draft();

    if (!draft.title.trim()) {
      return 'Tên công việc là trường bắt buộc.';
    }

    if (!draft.assigneeId) {
      return 'Cần chọn ít nhất 1 người xử lý chính.';
    }

    if (draft.startDate && draft.dueDate && draft.dueDate < draft.startDate) {
      return 'Hạn xử lý không được trước ngày bắt đầu.';
    }

    return '';
  });

  readonly taskTypeOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Chưa chọn' },
    ...(this.formOptions?.taskTypes ?? [])
  ]);
  readonly sourceOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Chưa chọn' },
    ...(this.formOptions?.sources ?? [])
  ]);
  readonly priorityOptions = computed<CustomSelectOption[]>(() => this.formOptions?.priorities ?? []);
  readonly urgencyOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Chưa chọn' },
    ...(this.formOptions?.urgencyLevels ?? [])
  ]);
  readonly securityOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Chưa chọn' },
    ...(this.formOptions?.securityLevels ?? [])
  ]);

  readonly departmentSelectOptions = computed<CustomSelectOption[]>(() =>
    [
      { value: null, label: 'Chưa chọn phòng ban' },
      ...(this.formOptions?.departments ?? []).map((department) => ({
        value: department.id,
        label: department.label
      }))
    ]
  );

  readonly projectSelectOptions = computed<CustomSelectOption[]>(() =>
    [
      { value: null, label: 'Chưa chọn' },
      ...this.projectOptions.map((project) => ({
        value: project.value,
        label: project.label
      }))
    ]
  );

  readonly peopleOptions = computed<CustomSelectOption[]>(() =>
    memberOptions(this.formOptions?.users ?? [], this.draft().departmentId, this.formOptions?.departments ?? []));

  /** What the server still needs before the work can go straight to its assignee. */
  readonly missingToAssign = computed(() => {
    const draft = this.draft();
    return [!draft.assigneeId && 'người xử lý chính', !draft.taskType && 'loại công việc', !draft.dueDate && 'hạn xử lý']
      .filter((item): item is string => !!item);
  });

  readonly suggestionQuery = computed(() => {
    const { departmentId, taskType, dueDate, urgencyLevel } = this.draft();
    return { departmentId, taskType, dueDate, urgencyLevel };
  });

  get templateOptions(): CustomSelectOption[] {
    return this.templates.map((item) => ({ value: item.id, label: item.name, description: item.departmentName }));
  }

  /** Fills the form; everything can still be changed before saving. */
  applyTemplate(id: string | null) {
    const template = this.templates.find((item) => item.id === id);
    this.templateId.set(template?.id ?? null);
    if (!template) return;
    const { content, suggested } = template;
    const known = (userId?: EntityId | null) => !!userId && !!this.formOptions?.users.some((user) => user.id === userId);
    const canAssign = !!this.formOptions?.permissions.canAssign;
    this.draft.update((draft) => ({
      ...draft, title: suggested.title, description: content.description ?? '', taskType: content.taskType ?? '', departmentId: template.departmentId,
      assigneeId: known(content.assigneeId) ? content.assigneeId! : null,
      collaboratorIds: canAssign ? (content.collaboratorIds ?? []).filter(known) : [], watcherIds: canAssign ? (content.watcherIds ?? []).filter(known) : [],
      startDate: suggested.startDate, dueDate: suggested.dueDate ?? '', priorityId: content.priorityId ?? 2, urgencyLevel: content.urgencyLevel ?? '',
      estimatedHours: content.estimatedHours ?? null, tags: [...(content.tags ?? [])],
      projectId: this.projectOptions.some((project) => project.value === content.projectId) ? content.projectId! : null
    }));
  }

  readonly quickText = signal('');
  readonly understood = signal<{ filled: string[]; notes: string[]; choices: TaskMemberOption[] } | null>(null);

  /** Fills in what the sentence says and leaves every other field alone. Nothing is saved. */
  readSentence() {
    if (!this.quickText().trim()) return;
    const found = parseQuickTask(this.quickText(), this.formOptions.users, new Date());
    const filled: string[] = [];
    this.draft.update((draft) => ({
      ...draft, title: found.title || draft.title, dueDate: found.dueDate ?? draft.dueDate,
      priorityId: found.priorityId ?? draft.priorityId, urgencyLevel: found.urgencyLevel ?? draft.urgencyLevel
    }));
    if (found.title) filled.push('tên công việc');
    if (found.dueDate) filled.push(`hạn ${new Date(`${found.dueDate}T00:00:00`).toLocaleDateString('vi', { weekday: 'long', day: '2-digit', month: '2-digit', year: 'numeric' })}`);
    if (found.priorityId) filled.push(`ưu tiên ${(this.formOptions.priorities.find((item) => item.value === found.priorityId)?.label ?? '').toLowerCase()}`.trim());
    this.understood.set({ filled, notes: found.notes, choices: found.choices });
    if (found.assignee) this.chooseAssignee(found.assignee);
    this.quickText.set('');
  }

  chooseAssignee(person: TaskMemberOption) {
    const department = this.formOptions.departments.find((item) => item.id === person.departmentId);
    this.draft.update((draft) => ({ ...draft, assigneeId: person.id, departmentId: draft.departmentId ?? department?.id ?? null }));
    this.understood.update((result) => result && { ...result, filled: [...result.filled, `người xử lý ${person.label}`], choices: [] });
  }

  updateField<K extends keyof TaskDraft>(field: K, value: TaskDraft[K]) {
    this.draft.update((draft) => ({ ...draft, [field]: value }));
  }

  addTag() {
    const tag = this.noteFields.tag().trim();
    if (!tag) return;
    if (!this.draft().tags.includes(tag)) this.updateField('tags', [...this.draft().tags, tag]);
    this.noteFields.tag.set('');
  }

  removeTag(tag: string) {
    this.updateField('tags', this.draft().tags.filter((item) => item !== tag));
  }

  createTask() {
    if (this.saving || this.validationMessage()) {
      return;
    }

    const draft = this.draft();

    this.create.emit({
      title: draft.title,
      description: draft.description,
      taskType: draft.taskType || undefined,
      departmentId: draft.departmentId ?? undefined,
      assigneeId: draft.assigneeId ?? undefined,
      collaboratorIds: draft.collaboratorIds,
      watcherIds: draft.watcherIds,
      startDate: this.fromDateInputValue(draft.startDate),
      dueDate: this.fromDateInputValue(draft.dueDate),
      priorityId: draft.priorityId,
      urgencyLevel: draft.urgencyLevel || undefined,
      securityLevel: draft.securityLevel || undefined,
      estimatedHours: draft.estimatedHours ?? undefined,
      files: this.files(),
      tags: draft.tags,
      projectId: draft.projectId ?? undefined,
      parentTaskId: undefined,
      source: draft.source || undefined
    });
  }

  updatePriority(value: string | number | null | Array<string | number>) {
    this.updateField('priorityId', typeof value === 'number' ? value : 2);
  }

  private fromDateInputValue(value: string) {
    return value ? new Date(`${value}T00:00:00`) : undefined;
  }
}
