import { Component, DestroyRef, computed, effect, inject, input, output, signal, untracked } from '@angular/core';

import { getTaskStatusLabel } from '../../../../core/constants/task-status.constants';
import { EntityId } from '../../../../core/models/common-id.model';
import { SimilarTask } from '../../../../core/models/task-suggestion.model';
import { TaskService } from '../../../../core/services/task.service';

/** Open work that says the same as a new title, or what a search without results may have meant. Only informs. */
@Component({
  selector: 'app-similar-tasks',
  standalone: true,
  template: `
    @if (items().length) {
      <div class="similar" role="status">
        <strong><i class="pi" [class.pi-clone]="duplicates()" [class.pi-search]="!duplicates()" aria-hidden="true"></i> {{ duplicates() ? 'Có vẻ giống việc đang mở' : 'Có phải bạn tìm' }}</strong>
        <ul>
          @for (item of items(); track item.id) {
            <li>
              @if (duplicates()) { <a [href]="'/tasks?taskId=' + item.id" target="_blank" rel="noopener">{{ item.title }}</a> }
              @else { <button type="button" (click)="open.emit(item.id)">{{ item.title }}</button> }
              <small>{{ item.code }} · {{ statusLabel(item.statusId ?? undefined) }} · {{ item.assigneeName ?? 'Chưa có người xử lý' }}</small>
            </li>
          }
        </ul>
        @if (duplicates()) { <small>Bạn vẫn tạo được nếu đây là việc khác. Công việc mở ở thẻ mới nên nội dung đang nhập không mất.</small> }
      </div>
    }`,
  styles: `
    :host { display: block; }
    .similar { padding: 12px 16px; border: 1px solid var(--etms-border); border-left: 4px solid var(--etms-tone-amber-fg); border-radius: 12px; background: var(--etms-surface); }
    strong { display: flex; align-items: center; gap: 8px; color: var(--etms-text-primary); font-size: 0.88rem; }
    .pi { color: var(--etms-tone-amber-fg); }
    ul { display: flex; flex-direction: column; gap: 8px; margin: 10px 0; padding: 0; list-style: none; }
    a, button { padding: 0; background: transparent; color: var(--etms-primary); font-size: 0.88rem; font-weight: 600; text-align: left; text-decoration: none; cursor: pointer; }
    a:hover, button:hover { text-decoration: underline; }
    small { display: block; color: var(--etms-text-secondary); font-size: 0.78rem; line-height: 1.5; }`
})
export class SimilarTasksComponent {
  private readonly tasks = inject(TaskService);
  readonly text = input.required<string>();
  readonly mode = input<'duplicate' | 'typing'>('duplicate');
  readonly open = output<EntityId>();
  readonly items = signal<SimilarTask[]>([]);
  readonly duplicates = computed(() => this.mode() === 'duplicate');
  readonly statusLabel = getTaskStatusLabel;
  private readonly wanted = computed(() => this.text().trim().replace(/\s+/g, ' '));
  private ticket = 0;
  private timer?: ReturnType<typeof setTimeout>;

  constructor() {
    effect(() => { const text = this.wanted(), mode = this.mode(); untracked(() => this.schedule(text, mode)); });
    inject(DestroyRef).onDestroy(() => { clearTimeout(this.timer); ++this.ticket; });
  }

  private schedule(text: string, mode: 'duplicate' | 'typing') {
    clearTimeout(this.timer);
    const ticket = ++this.ticket;
    this.items.set([]);
    // One word is never a duplicate, and too little to guess from.
    if (mode === 'duplicate' ? text.split(' ').length < 2 : text.length < 4) return;
    this.timer = setTimeout(async () => {
      try {
        const items = await this.tasks.getSimilar(text, mode);
        if (ticket === this.ticket) this.items.set(items);
      } catch { /* A hint that cannot be loaded is no reason to disturb. */ }
    }, 400);
  }
}
