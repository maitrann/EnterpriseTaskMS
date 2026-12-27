import { Component, DestroyRef, computed, effect, inject, input, output, signal, untracked } from '@angular/core';

import { getTaskStatusLabel } from '../../../../core/constants/task-status.constants';
import { EntityId } from '../../../../core/models/common-id.model';
import { Task, TaskDependencies, TaskDependency } from '../../../../core/models/task.model';
import { TaskService } from '../../../../core/services/task.service';
import { isoDay } from '../../../../core/utils/calendar';
import { isTaskFinished } from '../../../../core/utils/task-due';

/** What must be finished before this task, and what waits for it. The drawer runs the changes. */
@Component({
  selector: 'app-task-dependencies',
  standalone: true,
  templateUrl: './task-dependencies.component.html',
  styleUrl: './task-dependencies.component.scss'
})
export class TaskDependenciesComponent {
  private readonly tasks = inject(TaskService);
  readonly task = input.required<Task>();
  readonly add = output<EntityId>();
  readonly remove = output<EntityId>();
  readonly open = output<EntityId>();

  readonly links = signal<TaskDependencies | null>(null);
  readonly error = signal('');
  readonly search = signal('');
  readonly searching = signal(false);
  readonly found = signal<Task[]>([]);
  readonly finished = computed(() => isTaskFinished(this.task()));
  readonly statusLabel = getTaskStatusLabel;
  private loadTicket = 0;
  private searchTicket = 0;
  private timer?: ReturnType<typeof setTimeout>;

  constructor() {
    // The drawer hands over a new object after every saved change.
    effect(() => { const id = this.task().id; untracked(() => void this.load(id)); });
    inject(DestroyRef).onDestroy(() => { clearTimeout(this.timer); ++this.loadTicket; ++this.searchTicket; });
  }

  async load(id = this.task().id) {
    const ticket = ++this.loadTicket;
    this.error.set('');
    this.clearSearch();
    try {
      const links = await this.tasks.getDependencies(id);
      if (ticket === this.loadTicket) this.links.set(links);
    } catch {
      if (ticket === this.loadTicket) { this.links.set(null); this.error.set('Không tải được thứ tự công việc.'); }
    }
  }

  onSearch(value: string) {
    this.search.set(value);
    clearTimeout(this.timer);
    const ticket = ++this.searchTicket;
    if (value.trim().length < 2) { this.found.set([]); this.searching.set(false); return; }
    this.searching.set(true);
    this.timer = setTimeout(() => void this.find(value.trim(), ticket), 300);
  }

  private async find(search: string, ticket: number) {
    try {
      const page = await this.tasks.getPage({ page: 1, pageSize: 20, search, sort: 'updatedAt', direction: 'desc' }, true);
      if (ticket !== this.searchTicket) return;
      const linked = new Set([this.task().id, ...(this.links()?.waitsFor ?? []).map((item) => item.id)]);
      this.found.set(page.items.filter((item) => !linked.has(item.id) && !isTaskFinished(item)).slice(0, 6));
    } catch {
      if (ticket === this.searchTicket) this.found.set([]);
    } finally {
      if (ticket === this.searchTicket) this.searching.set(false);
    }
  }

  private clearSearch() {
    clearTimeout(this.timer);
    ++this.searchTicket;
    this.search.set('');
    this.found.set([]);
    this.searching.set(false);
  }

  dueLabel(item: TaskDependency) {
    return item.dueDate ? `hạn ${item.dueDate.split('-').reverse().join('/')}` : 'chưa có hạn';
  }
  /** The work to wait for is planned to end after this task: the plan cannot hold. */
  endsLater(item: TaskDependency) {
    const due = this.task().dueDate;
    return !item.finished && !!item.dueDate && !!due && item.dueDate > isoDay(due);
  }
}