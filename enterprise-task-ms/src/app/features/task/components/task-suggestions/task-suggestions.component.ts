import { Component, DestroyRef, computed, effect, inject, input, output, signal, untracked } from '@angular/core';

import { EntityId } from '../../../../core/models/common-id.model';
import { TaskSuggestionQuery, TaskSuggestions } from '../../../../core/models/task-suggestion.model';
import { TaskService } from '../../../../core/services/task.service';
import { suggestionText } from '../../../../core/utils/suggestion-text';

const PRIORITIES = ['', 'Thấp', 'Trung bình', 'Cao', 'Khẩn cấp'];

/** Who could take the work and how urgent it looks. Choosing one only fills the form; saving stays with the person. */
@Component({
  selector: 'app-task-suggestions',
  standalone: true,
  template: `
    <div class="head"><strong><i class="pi pi-lightbulb" aria-hidden="true"></i> Gợi ý</strong>
      <small>Tính bằng quy tắc từ những việc bạn được xem. Bạn là người quyết định.</small></div>
    @if (error()) {
      <p class="note" role="status">Chưa lấy được gợi ý. Bạn vẫn điền và lưu bình thường. <button type="button" class="ds-action" (click)="load()">Thử lại</button></p>
    } @else if (loading() && !data()) {
      <p class="note loading-note" role="status">Đang tìm gợi ý...</p>
    } @else {
      @if (people()) {
        @if (data()?.assignees; as list) {
          <h5>Nên giao cho</h5>
          <ul [class.stale]="loading()">
            @for (person of list; track person.userId) {
              <li><span><b>{{ person.name }}</b><small>{{ text(person.reasons) }}</small></span>
                @if (person.userId === assigneeId()) { <em>Đang chọn</em> }
                @else { <button type="button" class="ui-button-ghost" [attr.aria-label]="'Chọn ' + person.name" (click)="assignee.emit(person.userId)">Chọn</button> }</li>
            } @empty { <li class="note">Phòng ban này chưa có ai phù hợp.</li> }
          </ul>
        } @else if (!query().departmentId) { <p class="note">Chọn phòng ban phụ trách để có gợi ý người xử lý.</p> }
        @else if (data()) { <p class="note">Bạn không phụ trách phòng ban này nên không có gợi ý người xử lý.</p> }
      }
      @if (priorities()) {
        @if (data()?.priority; as item) {
          <h5>Nên đặt mức ưu tiên</h5>
          <ul [class.stale]="loading()"><li><span><b>{{ names[item.priorityId] }}</b><small>{{ text(item.reasons) }}</small></span>
            @if (item.priorityId === priorityId()) { <em>Đang chọn</em> }
            @else { <button type="button" class="ui-button-ghost" [attr.aria-label]="'Đặt ưu tiên ' + names[item.priorityId]" (click)="priority.emit(item.priorityId)">Áp dụng</button> }</li></ul>
        } @else { <p class="note">Chọn hạn xử lý hoặc mức độ khẩn để có gợi ý mức ưu tiên.</p> }
      }
    }`,
  styles: `
    :host { display: block; padding: 16px 18px; border: 1px solid var(--etms-border-strong); border-radius: 14px; background: var(--etms-surface); }
    .head { display: flex; flex-wrap: wrap; align-items: baseline; gap: 4px 12px; }
    .head strong { color: var(--etms-text-primary); }
    .head .pi { color: var(--etms-tone-amber-fg); }
    small, .note { color: var(--etms-text-secondary); font-size: 0.8rem; line-height: 1.5; }
    .note { margin: 10px 0 0; }
    h5 { margin: 14px 0 6px; color: var(--etms-text-muted); font-size: 0.8rem; }
    ul { display: flex; flex-direction: column; gap: 8px; margin: 0; padding: 0; list-style: none; }
    .stale { opacity: 0.55; }
    li { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 6px 12px; }
    li span { display: flex; flex: 1 1 150px; flex-direction: column; min-width: 0; }
    b { color: var(--etms-text-primary); font-size: 0.88rem; }
    button { flex-shrink: 0; }
    em { flex-shrink: 0; color: var(--etms-tone-green-fg); font-size: 0.8rem; font-style: normal; font-weight: 700; }`
})
export class TaskSuggestionsComponent {
  private readonly tasks = inject(TaskService);
  readonly query = input.required<TaskSuggestionQuery>();
  readonly people = input(true);
  readonly priorities = input(true);
  readonly assigneeId = input<EntityId | null | undefined>(null);
  readonly priorityId = input<number | null | undefined>(null);
  readonly assignee = output<EntityId>();
  readonly priority = output<number>();

  readonly data = signal<TaskSuggestions | null>(null);
  readonly loading = signal(false);
  readonly error = signal(false);
  readonly names = PRIORITIES;
  private readonly key = computed(() => JSON.stringify(this.query()));
  private ticket = 0;
  private timer?: ReturnType<typeof setTimeout>;

  constructor() {
    // Typing in other fields leaves the key alone, so it asks nothing.
    effect(() => { this.key(); untracked(() => this.schedule()); });
    inject(DestroyRef).onDestroy(() => { clearTimeout(this.timer); ++this.ticket; });
  }

  text(reasons: Parameters<typeof suggestionText>[0]) { return suggestionText(reasons).join(' · '); }

  private schedule() {
    clearTimeout(this.timer);
    ++this.ticket;
    const { taskId, departmentId, dueDate, urgencyLevel } = this.query();
    if (!taskId && !departmentId && !dueDate && !urgencyLevel) { this.data.set(null); this.loading.set(false); this.error.set(false); return; }
    this.loading.set(true);
    this.timer = setTimeout(() => void this.load(), 300);
  }

  async load() {
    const ticket = ++this.ticket;
    this.loading.set(true);
    this.error.set(false);
    try {
      const data = await this.tasks.getSuggestions(this.query());
      if (ticket === this.ticket) this.data.set(data);
    } catch {
      if (ticket === this.ticket) { this.data.set(null); this.error.set(true); }
    } finally {
      if (ticket === this.ticket) this.loading.set(false);
    }
  }
}
