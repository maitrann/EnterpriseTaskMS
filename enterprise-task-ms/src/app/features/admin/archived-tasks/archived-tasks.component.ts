import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import { getTaskStatusLabel } from '../../../core/constants/task-status.constants';
import { ArchivedTask } from '../../../core/models/task.model';
import { TaskApiClient } from '../../../core/services/task-api.client';
import { LoadingPanelComponent } from '../../../shared/ui/loading-panel/loading-panel.component';

const REFUSALS: Record<string, string> = {
  ParentArchived: 'Công việc cha cũng đang được lưu trữ. Hãy khôi phục công việc cha trước.',
  ProjectEnded: 'Dự án của công việc này đã kết thúc. Hãy mở lại dự án trước.',
  DepartmentInactive: 'Phòng ban của công việc này đã ngừng hoạt động.'
};

@Component({
  selector: 'app-archived-tasks',
  imports: [DatePipe, RouterLink, LoadingPanelComponent],
  templateUrl: './archived-tasks.component.html',
  styleUrl: './archived-tasks.component.scss'
})
export class ArchivedTasksComponent {
  private readonly api = inject(TaskApiClient);
  readonly items = signal<ArchivedTask[]>([]);
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pageSize = 25;
  readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / this.pageSize)));
  readonly search = signal('');
  readonly loading = signal(true);
  readonly loaded = signal(false);
  readonly error = signal('');
  readonly restored = signal<ArchivedTask | null>(null);
  /** The task being restored, and why the last one could not be. */
  readonly restoring = signal<string | null>(null);
  readonly refusal = signal<{ id: string; message: string } | null>(null);
  readonly statusLabel = (id: number | null) => getTaskStatusLabel(id ?? undefined);
  private ticket = 0;

  constructor() { void this.load(1); }

  find(value: string) { this.search.set(value.trim()); return this.load(1); }

  async load(page: number) {
    const ticket = ++this.ticket;
    this.loading.set(true); this.error.set(''); this.refusal.set(null);
    try {
      const result = await this.api.getArchived(this.search(), page, this.pageSize);
      if (ticket !== this.ticket) return;
      this.items.set(result.items); this.total.set(result.total); this.page.set(page); this.loaded.set(true);
    } catch { if (ticket === this.ticket) this.error.set('Không tải được danh sách. Vui lòng thử lại.'); }
    finally { if (ticket === this.ticket) this.loading.set(false); }
  }

  async restore(task: ArchivedTask) {
    if (this.restoring()) return;
    this.restoring.set(String(task.id)); this.refusal.set(null); this.restored.set(null);
    try {
      await this.api.restoreTask(task.id);
      this.restored.set(task);
      this.items.update((items) => items.filter((item) => item.id !== task.id));
      await this.load(!this.items().length && this.page() > 1 ? this.page() - 1 : this.page());
    } catch (error) {
      const reason = error instanceof HttpErrorResponse ? String(error.error?.type ?? '').replace('restore:', '') : '';
      this.refusal.set({ id: String(task.id), message: REFUSALS[reason] ?? 'Chưa khôi phục được. Hãy tải lại danh sách rồi thử lại.' });
    } finally { this.restoring.set(null); }
  }
}
