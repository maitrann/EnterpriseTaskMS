import { CdkDragDrop, DragDropModule } from '@angular/cdk/drag-drop';
import { Component, computed, input, output } from '@angular/core';

import { EntityId } from '../../../../core/models/common-id.model';
import { Task } from '../../../../core/models/task.model';
import { isoDay, monthDays, shiftMonth } from '../../../../core/utils/calendar';
import { getTaskDueState, isTaskFinished } from '../../../../core/utils/task-due';

const SHOWN_PER_DAY = 3;

/** One month of deadlines. The board loads the tasks, so filters and access rules are the same in both views. */
@Component({
  selector: 'app-task-calendar',
  standalone: true,
  imports: [DragDropModule],
  templateUrl: './task-calendar.component.html',
  styleUrl: './task-calendar.component.scss'
})
export class TaskCalendarComponent {
  readonly month = input.required<string>();
  readonly tasks = input.required<Task[]>();
  readonly openingId = input<EntityId | null>(null);
  readonly monthChange = output<string>();
  readonly open = output<Task>();
  /** A task dropped on another day (yyyy-MM-dd). */
  readonly reschedule = output<{ task: Task; day: string }>();
  readonly dragStart = output<void>();
  readonly dragEnd = output<void>();

  readonly weekdays = ['Thứ 2', 'Thứ 3', 'Thứ 4', 'Thứ 5', 'Thứ 6', 'Thứ 7', 'Chủ nhật'];
  readonly title = computed(() => `Tháng ${Number(this.month().slice(5))}, ${this.month().slice(0, 4)}`);
  readonly isEmpty = computed(() => !this.days().some((day) => day.inMonth && day.tasks.length));
  readonly days = computed(() => {
    const byDay = new Map<string, Task[]>();
    for (const task of this.tasks()) {
      if (!task.dueDate) continue;
      const key = isoDay(task.dueDate);
      byDay.set(key, [...(byDay.get(key) ?? []), task]);
    }
    const today = isoDay(new Date());
    return monthDays(this.month()).map((date, index) => {
      const key = isoDay(date);
      return { key, number: date.getDate(), weekday: this.weekdays[index % 7], inMonth: key.startsWith(this.month()), isToday: key === today, tasks: byDay.get(key) ?? [] };
    });
  });
  /** Days the reader asked to see in full. */
  private readonly expanded = new Set<string>();

  shown(day: { key: string; tasks: Task[] }) {
    return this.expanded.has(day.key) || day.tasks.length <= SHOWN_PER_DAY + 1 ? day.tasks : day.tasks.slice(0, SHOWN_PER_DAY);
  }
  expand(key: string) { this.expanded.add(key); }
  move(by: number) { this.monthChange.emit(shiftMonth(this.month(), by)); }
  goToday() { this.monthChange.emit(isoDay(new Date()).slice(0, 7)); }

  /** The phone view is a list of days, where a drag would fight with scrolling. */
  private readonly narrow = globalThis.matchMedia?.('(max-width: 720px)');
  canMove(task: Task) { return !!task.canUpdate && !!task.canChangeDeadline && !isTaskFinished(task) && !this.narrow?.matches; }
  readonly anyMovable = computed(() => this.tasks().some((task) => this.canMove(task)));
  drop(event: CdkDragDrop<string, string, Task>) {
    if (event.previousContainer !== event.container) this.reschedule.emit({ task: event.item.data, day: event.container.data });
  }

  tone(task: Task) {
    return isTaskFinished(task) ? 'finished' : getTaskDueState(task);
  }
  hint(task: Task) {
    const state = { finished: 'đã kết thúc', overdue: 'trễ hạn', warning: 'sắp đến hạn', normal: 'đúng tiến độ' }[this.tone(task)];
    return `${task.code} · ${task.title} (${state})`;
  }
}