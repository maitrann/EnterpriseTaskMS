import { Component, DestroyRef, computed, effect, inject, input, signal, untracked } from '@angular/core';

import { Task } from '../../../../core/models/task.model';
import { TaskRisk } from '../../../../core/models/task-suggestion.model';
import { TaskService } from '../../../../core/services/task.service';
import { RISK_LABELS, suggestionText } from '../../../../core/utils/suggestion-text';

/** How likely the deadline is to be missed, and why. Fixed rules on the server, nothing is saved. */
@Component({
  selector: 'app-task-risk',
  standalone: true,
  template: `
    @if (error()) {
      <p class="ds-load-error" role="alert">Chưa tính được nguy cơ trễ. <button class="ds-action" type="button" (click)="load()">Thử lại</button></p>
    } @else if (risk(); as data) {
      @if (data.level !== 'finished') {
        <section class="risk" [class]="'risk level-' + data.level" aria-label="Nguy cơ trễ hạn">
          <strong><i class="pi" [class.pi-exclamation-triangle]="data.level === 'high' || data.level === 'medium'" [class.pi-check-circle]="data.level === 'low'" [class.pi-question-circle]="data.level === 'unknown'" aria-hidden="true"></i> {{ label() }}</strong>
          @if (reasons().length) { <ul>@for (reason of reasons(); track reason) { <li>{{ reason }}</li> }</ul> }
          <small>Tính bằng quy tắc từ những việc bạn được xem.</small>
        </section>
      }
    } @else {
      <p class="loading-note" role="status">Đang tính nguy cơ trễ...</p>
    }`,
  styles: `
    :host { display: block; }
    .risk { padding: 14px 18px; border: 1px solid var(--etms-border); border-left-width: 4px; border-radius: 14px; background: var(--etms-surface); color: var(--etms-text-muted); font-size: 0.86rem; }
    strong { display: flex; align-items: center; gap: 8px; color: var(--etms-text-primary); font-size: 0.95rem; }
    ul { margin: 8px 0 0; padding-left: 20px; line-height: 1.6; }
    small { display: block; margin-top: 8px; color: var(--etms-text-secondary); }
    .level-high { border-left-color: var(--etms-tone-red-fg); background: var(--etms-tone-red-bg); }
    .level-high .pi { color: var(--etms-tone-red-fg); }
    .level-medium { border-left-color: var(--etms-tone-amber-fg); background: var(--etms-tone-amber-bg); }
    .level-medium .pi { color: var(--etms-tone-amber-fg); }
    .level-low { border-left-color: var(--etms-tone-green-fg); }
    .level-low .pi { color: var(--etms-tone-green-fg); }`
})
export class TaskRiskComponent {
  private readonly tasks = inject(TaskService);
  readonly task = input.required<Task>();
  readonly risk = signal<TaskRisk | null>(null);
  readonly error = signal(false);
  readonly label = computed(() => RISK_LABELS[this.risk()?.level ?? 'finished']);
  readonly reasons = computed(() => suggestionText(this.risk()?.reasons ?? []));
  private ticket = 0;

  constructor() {
    // The drawer hands over a new object after every saved change.
    effect(() => { const id = this.task().id; untracked(() => void this.load(id)); });
    inject(DestroyRef).onDestroy(() => ++this.ticket);
  }

  async load(id = this.task().id) {
    const ticket = ++this.ticket;
    this.error.set(false);
    try {
      const risk = await this.tasks.getRisk(id);
      if (ticket === this.ticket) this.risk.set(risk);
    } catch {
      if (ticket === this.ticket) { this.risk.set(null); this.error.set(true); }
    }
  }
}
