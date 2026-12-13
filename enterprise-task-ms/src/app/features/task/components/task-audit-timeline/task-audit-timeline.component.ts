import { CommonModule } from '@angular/common';
import { Component, computed, inject, input, signal, effect, untracked } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';

import { TaskTimelineEntry } from '../../../../core/models/audit.model';
import { EntityId } from '../../../../core/models/common-id.model';
import { AuditService, actionLabel, changeLines, groupTimeline } from '../../../../core/services/audit.service';

/** P2-03: paged audit history of one task, grouped by request (correlation id). */
@Component({
  selector: 'app-task-audit-timeline',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './task-audit-timeline.component.html',
  styleUrl: './task-audit-timeline.component.scss'
})
export class TaskAuditTimelineComponent {
  private readonly audit = inject(AuditService);

  readonly taskId = input.required<EntityId>();
  readonly pageSize = 20;

  readonly entries = signal<TaskTimelineEntry[]>([]);
  readonly totalItems = signal(0);
  readonly page = signal(0);
  readonly loading = signal(false);
  readonly error = signal('');

  readonly groups = computed(() => groupTimeline(this.entries()));
  readonly hasMore = computed(() => this.entries().length < this.totalItems());

  readonly actionLabel = actionLabel;
  readonly changeLines = changeLines;

  constructor() {
    effect(() => {
      // Only the task id is a dependency: loading reads/writes page and loading signals,
      // which must not re-trigger this effect (that would reload forever).
      const id = String(this.taskId() ?? '');
      untracked(() => {
        this.entries.set([]);
        this.totalItems.set(0);
        this.page.set(0);
        if (id) void this.loadNext(id);
      });
    });
  }

  /** Reload from the first page, e.g. after a change in the task drawer. */
  async refresh(): Promise<void> {
    this.entries.set([]);
    this.page.set(0);
    await this.loadNext(String(this.taskId()));
  }

  async loadMore(): Promise<void> {
    await this.loadNext(String(this.taskId()));
  }

  private async loadNext(taskId: string): Promise<void> {
    if (this.loading()) return;
    this.loading.set(true);
    this.error.set('');
    try {
      const next = this.page() + 1;
      const result = await this.audit.taskTimeline(taskId, next, this.pageSize);
      if (taskId !== String(this.taskId())) return;
      this.entries.update((rows) => [...rows, ...result.items]);
      this.totalItems.set(result.totalItems);
      this.page.set(next);
    } catch (error) {
      this.error.set(error instanceof HttpErrorResponse && error.status === 404
        ? 'Bạn không có quyền xem lịch sử của công việc này.'
        : 'Không tải được lịch sử thay đổi. Vui lòng thử lại.');
    } finally {
      this.loading.set(false);
    }
  }
}
