import { HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { EntityId } from '../../core/models/common-id.model';
import { PROJECT_STATUS_LABELS, Project } from '../../core/models/project.model';
import { TaskFormOptions } from '../../core/models/task-form.model';
import { ProjectService } from '../../core/services/project.service';
import { CustomSelectComponent, CustomSelectOption } from '../../shared/ui/custom-select/custom-select.component';
import { DialogDirective } from '../../shared/ui/dialog/dialog.directive';
import { memberOptions } from '../task/components/task-member-options';

const REFUSALS: Record<string, string> = {
  Changed: 'Dự án vừa được người khác sửa. Hãy đóng cửa sổ và mở lại để xem bản mới.',
  CodeTaken: 'Mã dự án này đã được dùng. Hãy chọn mã khác, hoặc để trống để app tự đặt.',
  OpenTasks: 'Dự án còn công việc đang mở nên chưa kết thúc được. Hãy hoàn tất, hủy hoặc chuyển các việc đó trước.',
  UnknownPerson: 'Có người trong danh sách không còn hoạt động. Hãy chọn lại.',
  UnknownDepartment: 'Phòng ban này đã ngừng hoạt động. Hãy chọn phòng ban khác.'
};
const day = (value?: Date) => value ? `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}` : '';

@Component({
  selector: 'app-project-form',
  imports: [FormsModule, CustomSelectComponent, DialogDirective],
  templateUrl: './project-form.component.html',
  styleUrls: ['../task/components/task-create-modal/task-create-modal.component.scss']
})
export class ProjectFormComponent implements OnInit {
  private readonly service = inject(ProjectService);
  /** Null creates a project. */
  readonly project = input<Project | null>(null);
  readonly formOptions = input.required<TaskFormOptions>();
  readonly saved = output<EntityId>();
  readonly closed = output<void>();

  readonly draft = signal({ code: '', name: '', description: '', departmentId: null as number | null, ownerId: null as EntityId | null, startDate: '', endDate: '', status: 'planning', memberIds: [] as EntityId[] });
  readonly saving = signal(false);
  readonly error = signal('');

  readonly statusOptions: CustomSelectOption[] = Object.entries(PROJECT_STATUS_LABELS).map(([value, label]) => ({ value, label }));
  readonly departmentOptions = computed<CustomSelectOption[]>(() => {
    const options = (this.formOptions().departments ?? []).map((item) => ({ value: item.id, label: item.label })), current = this.project()?.departmentId;
    // Whoever leads a project of another department keeps it there.
    return current && !options.some((item) => item.value === current) ? [{ value: current, label: 'Phòng ban hiện tại' }, ...options] : options;
  });
  /** The staff list may leave out people of other departments, or who have left; those on the project stay visible. */
  readonly peopleOptions = computed<CustomSelectOption[]>(() => {
    const project = this.project(), users = this.formOptions().users ?? [];
    const own = [...(project?.ownerId ? [{ id: project.ownerId, name: project.ownerName ?? '' }] : []), ...(project?.members ?? [])];
    const missing = own.filter((person, index) => !users.some((user) => user.id === person.id) && own.findIndex((item) => item.id === person.id) === index);
    return [...memberOptions(users, this.draft().departmentId, this.formOptions().departments ?? []), ...missing.map((person) => ({ value: person.id, label: person.name || 'Không rõ tên' }))];
  });
  readonly ownerOptions = computed<CustomSelectOption[]>(() => [{ value: null, label: 'Chưa chọn' }, ...this.peopleOptions()]);
  readonly invalid = computed(() => {
    const draft = this.draft();
    if (!draft.name.trim()) return 'Nhập tên dự án.';
    if (!draft.departmentId) return 'Chọn phòng ban của dự án.';
    if (draft.startDate && draft.endDate && draft.endDate < draft.startDate) return 'Ngày kết thúc không được trước ngày bắt đầu.';
    return '';
  });

  // Runs before the window takes its first look at the draft.
  ngOnInit() {
    const project = this.project(), departments = this.formOptions().departments ?? [];
    if (project) this.draft.set({ code: project.code ?? '', name: project.name, description: project.description ?? '', departmentId: project.departmentId ?? null, ownerId: project.ownerId ?? null,
      startDate: day(project.startDate), endDate: day(project.endDate), status: project.status ?? 'planning', memberIds: project.members.map((member) => member.id) });
    else if (departments.length === 1) this.set('departmentId', departments[0].id);
  }

  set<K extends keyof ReturnType<typeof this.draft>>(field: K, value: ReturnType<typeof this.draft>[K]) { this.draft.update((draft) => ({ ...draft, [field]: value })); }

  async save() {
    const draft = this.draft();
    if (this.saving() || this.invalid()) return;
    this.saving.set(true); this.error.set('');
    try {
      this.saved.emit(await this.service.save(this.project()?.id ?? null, {
        code: draft.code.trim() || null, name: draft.name.trim(), description: draft.description.trim() || null, departmentId: draft.departmentId!, ownerId: draft.ownerId,
        startDate: draft.startDate || null, endDate: draft.endDate || null, status: draft.status, memberIds: draft.memberIds, expectedRevision: this.project()?.revision ?? null
      }));
    } catch (error) {
      const response = error instanceof HttpErrorResponse ? error : null, reason = String(response?.error?.type ?? '').replace('project:', '');
      this.error.set(REFUSALS[reason] ?? (response?.status === 403 ? 'Bạn không có quyền lưu dự án cho phòng ban này.' : 'Chưa lưu được dự án. Nội dung vẫn còn đây, hãy thử lại.'));
    } finally { this.saving.set(false); }
  }
}
