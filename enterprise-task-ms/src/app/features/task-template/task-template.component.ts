import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { EntityId } from '../../core/models/common-id.model';
import { ProjectService } from '../../core/services/project.service';
import { TaskService } from '../../core/services/task.service';
import { RepeatKind, TaskTemplate, TaskTemplateService, WEEKDAYS, repeatLabel } from '../../core/services/task-template.service';
import { labelClass } from '../../core/utils/task-label';
import { CustomSelectComponent, CustomSelectOption } from '../../shared/ui/custom-select/custom-select.component';
import { DialogDirective } from '../../shared/ui/dialog/dialog.directive';
import { LoadingPanelComponent } from '../../shared/ui/loading-panel/loading-panel.component';
import { memberOptions } from '../task/components/task-member-options';

interface TemplateDraft {
  id: string | null;
  name: string;
  departmentId: number | null;
  title: string;
  description: string;
  taskType: string;
  projectId: EntityId | null;
  assigneeId: EntityId | null;
  collaboratorIds: EntityId[];
  watcherIds: EntityId[];
  priorityId: number;
  urgencyLevel: string;
  estimatedHours: number | null;
  dueInDays: number | null;
  tags: string;
  repeatKind: RepeatKind | null;
  repeatDay: number;
}

@Component({
  selector: 'app-task-template',
  standalone: true,
  imports: [FormsModule, RouterLink, CustomSelectComponent, LoadingPanelComponent, DialogDirective],
  templateUrl: './task-template.component.html',
  styleUrls: ['../task/components/task-create-modal/task-create-modal.component.scss', './task-template.component.scss']
})
export class TaskTemplateComponent {
  private readonly service = inject(TaskTemplateService);
  private readonly projects = inject(ProjectService);
  readonly formOptions = inject(TaskService).formOptions;

  readonly templates = signal<TaskTemplate[]>([]);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly note = signal('');
  readonly draft = signal<TemplateDraft | null>(null);
  readonly saving = signal(false);
  readonly saveError = signal('');
  /** The template waiting for a second click before it is deleted. */
  readonly confirming = signal<string | null>(null);
  readonly deleting = signal(false);

  readonly canCreate = computed(() => !!this.formOptions().permissions?.canAssign);
  readonly repeating = computed(() => this.templates().filter((item) => item.repeatKind).length);
  readonly weekdays = WEEKDAYS;
  readonly monthDays = Array.from({ length: 31 }, (_, index) => index + 1);
  readonly tokens = ['{tháng}', '{tháng trước}', '{tuần}', '{ngày}'];
  readonly repeatKinds: { value: RepeatKind | null; label: string }[] = [{ value: null, label: 'Không lặp' }, { value: 'weekly', label: 'Hằng tuần' }, { value: 'monthly', label: 'Hằng tháng' }];
  readonly repeatLabel = repeatLabel;
  readonly labelClass = labelClass;

  private readonly none = { value: '', label: 'Chưa chọn' };
  readonly typeOptions = computed<CustomSelectOption[]>(() => [this.none, ...(this.formOptions().taskTypes ?? [])]);
  readonly urgencyOptions = computed<CustomSelectOption[]>(() => [this.none, ...(this.formOptions().urgencyLevels ?? [])]);
  readonly priorityOptions = computed<CustomSelectOption[]>(() => this.formOptions().priorities ?? []);
  readonly departmentOptions = computed<CustomSelectOption[]>(() => (this.formOptions().departments ?? []).map((item) => ({ value: item.id, label: item.label })));
  readonly projectOptions = computed<CustomSelectOption[]>(() => [{ value: null, label: 'Chưa chọn' }, ...this.projects.getProjectOptions().filter((project) => !project.ended || project.value === this.draft()?.projectId)]);
  readonly peopleOptions = computed<CustomSelectOption[]>(() => memberOptions(this.formOptions().users ?? [], this.draft()?.departmentId, this.formOptions().departments ?? []));
  readonly assigneeOptions = computed<CustomSelectOption[]>(() => [{ value: null, label: 'Chưa chọn' }, ...this.peopleOptions()]);

  readonly invalid = computed(() => {
    const draft = this.draft();
    if (!draft) return '';
    if (!draft.name.trim()) return 'Đặt tên cho mẫu để dễ tìm lại.';
    if (!draft.departmentId) return 'Chọn phòng ban dùng mẫu này.';
    if (!draft.title.trim()) return 'Nhập tên công việc sẽ được tạo.';
    if (draft.dueInDays !== null && (!Number.isInteger(draft.dueInDays) || draft.dueInDays < 0 || draft.dueInDays > 365)) return 'Số ngày làm phải là số nguyên từ 0 đến 365.';
    if (draft.estimatedHours !== null && draft.estimatedHours < 0) return 'Số giờ dự kiến không được âm.';
    return '';
  });
  /** A repeated task nobody is given, or without a deadline, stays in the first column. */
  readonly missing = computed(() => {
    const draft = this.draft();
    if (!draft?.repeatKind) return '';
    return [!draft.assigneeId && 'người xử lý chính', !draft.taskType && 'loại công việc', draft.dueInDays === null && 'số ngày làm'].filter(Boolean).join(', ');
  });

  constructor() { void this.load(); }

  async load() {
    this.loading.set(true); this.error.set('');
    try { this.templates.set(await this.service.list()); }
    catch { this.error.set('Không tải được danh sách mẫu. Vui lòng thử lại.'); }
    finally { this.loading.set(false); }
  }

  open(template?: TaskTemplate) {
    const content = template?.content, departments = this.formOptions().departments ?? [];
    this.saveError.set(''); this.note.set(''); this.confirming.set(null);
    this.draft.set({
      id: template?.id ?? null, name: template?.name ?? '', departmentId: template?.departmentId ?? (departments.length === 1 ? departments[0].id : null),
      title: content?.title ?? '', description: content?.description ?? '', taskType: content?.taskType ?? '', projectId: content?.projectId ?? null,
      assigneeId: content?.assigneeId ?? null, collaboratorIds: content?.collaboratorIds ?? [], watcherIds: content?.watcherIds ?? [],
      priorityId: content?.priorityId ?? 2, urgencyLevel: content?.urgencyLevel ?? '', estimatedHours: content?.estimatedHours ?? null,
      dueInDays: content ? content.dueInDays ?? null : 3, tags: (content?.tags ?? []).join(', '), repeatKind: template?.repeatKind ?? null, repeatDay: template?.repeatDay ?? 1
    });
  }
  close() { if (!this.saving()) this.draft.set(null); }
  set<K extends keyof TemplateDraft>(field: K, value: TemplateDraft[K]) { this.draft.update((draft) => draft && { ...draft, [field]: value }); }
  setNumber(field: 'dueInDays' | 'estimatedHours', value: string | number | null) { this.set(field, value === '' || value === null ? null : Number(value)); }
  setKind(kind: RepeatKind | null) { this.draft.update((draft) => draft && { ...draft, repeatKind: kind, repeatDay: 1 }); }
  addToken(token: string) { this.set('title', `${this.draft()?.title ?? ''} ${token}`.trim()); }

  async save() {
    const draft = this.draft();
    if (!draft || this.saving() || this.invalid()) return;
    this.saving.set(true); this.saveError.set('');
    try {
      await this.service.save(draft.id, {
        name: draft.name.trim(), departmentId: draft.departmentId!, repeatKind: draft.repeatKind, repeatDay: draft.repeatKind ? draft.repeatDay : null,
        content: {
          title: draft.title.trim(), description: draft.description.trim() || null, taskType: draft.taskType || null, projectId: draft.projectId, assigneeId: draft.assigneeId,
          collaboratorIds: draft.collaboratorIds, watcherIds: draft.watcherIds, priorityId: draft.priorityId, urgencyLevel: draft.urgencyLevel || null,
          estimatedHours: draft.estimatedHours, dueInDays: draft.dueInDays, tags: [...new Set(draft.tags.split(',').map((tag) => tag.trim()).filter(Boolean))]
        }
      });
      this.draft.set(null);
      this.note.set(`Đã lưu mẫu "${draft.name.trim()}".`);
      await this.load();
    } catch (error) {
      const status = error instanceof HttpErrorResponse ? error.status : 0;
      this.saveError.set(status === 409 ? 'Có người, dự án hoặc phòng ban trong mẫu không còn dùng được. Hãy chọn lại.'
        : status === 403 ? 'Bạn không có quyền lưu mẫu cho phòng ban này.' : 'Chưa lưu được mẫu. Vui lòng thử lại.');
    } finally { this.saving.set(false); }
  }

  async remove(template: TaskTemplate) {
    if (this.deleting()) return;
    if (this.confirming() !== template.id) { this.confirming.set(template.id); return; }
    this.deleting.set(true); this.error.set('');
    try {
      await this.service.delete(template.id);
      this.templates.update((items) => items.filter((item) => item.id !== template.id));
      this.note.set(`Đã xóa mẫu "${template.name}". Những công việc đã tạo từ mẫu vẫn còn.`);
    } catch { this.error.set('Chưa xóa được mẫu. Vui lòng thử lại.'); }
    finally { this.deleting.set(false); this.confirming.set(null); }
  }

  personName(id?: EntityId | null) {
    if (!id) return 'Chưa chọn';
    const users = this.formOptions().users ?? [];
    // Nobody can be judged as gone before the list has arrived.
    return users.length ? users.find((user) => user.id === id)?.label ?? 'Người không còn hoạt động' : 'Đang tải...';
  }
  day(iso: string) { return iso.split('-').reverse().join('/'); }
}
