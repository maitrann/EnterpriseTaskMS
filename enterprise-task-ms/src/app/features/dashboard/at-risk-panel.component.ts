import { Component, inject, signal } from '@angular/core';
import { RouterModule } from '@angular/router';

import { TaskAtRisk } from '../../core/models/task-suggestion.model';
import { DashboardService } from '../../core/services/dashboard.service';
import { RISK_LABELS, suggestionText } from '../../core/utils/suggestion-text';
import { LoadingPanelComponent } from '../../shared/ui/loading-panel/loading-panel.component';

/** Work that is not late yet but likely to be, while there is still time to act. */
@Component({
  selector: 'app-at-risk-panel',
  standalone: true,
  imports: [RouterModule, LoadingPanelComponent],
  template: `
    <div class="ds-panel-head"><div><h3>Có thể sẽ trễ</h3>
      <p>Việc chưa trễ nhưng có dấu hiệu, tính bằng quy tắc từ tiến độ, hạn, việc phải chờ và khối lượng của người xử lý.</p></div></div>
    @if (error()) {
      <div class="ds-load-error" role="alert"><span>Chưa tính được nguy cơ trễ.</span><button class="ds-action" type="button" (click)="load()">Thử lại</button></div>
    } @else if (!items()) {
      <app-loading-panel class="compact" label="Đang tính nguy cơ trễ..." />
    } @else {
      <ul>
        @for (item of items(); track item.id) {
          <li [class]="'level-' + item.level">
            <div><a routerLink="/tasks" [queryParams]="{ taskId: item.id }">{{ item.title }}</a>
              <small>{{ item.code }} · {{ item.assigneeName ?? 'Chưa có người xử lý' }} · hạn {{ day(item.dueDate) }} · xong {{ item.progress }}%</small>
              <p>{{ text(item) }}</p></div>
            <span class="level">{{ labels[item.level] }}</span>
          </li>
        } @empty { <li class="none">Chưa thấy việc nào có dấu hiệu trễ.</li> }
      </ul>
    }`,
  styles: `
    :host { display: block; padding: 24px; }
    ul { display: flex; flex-direction: column; gap: 12px; margin: 0; padding: 0; list-style: none; }
    li { display: flex; align-items: flex-start; justify-content: space-between; gap: 16px; padding: 14px 18px; border: 1px solid var(--etms-border); border-left: 4px solid var(--etms-tone-amber-fg); border-radius: 14px; background: var(--etms-surface); }
    li.level-high { border-left-color: var(--etms-tone-red-fg); }
    li.none { border-left-width: 1px; border-left-color: var(--etms-border); color: var(--etms-text-secondary); }
    li div { min-width: 0; }
    a { color: var(--etms-text-primary); font-weight: 700; text-decoration: none; }
    a:hover { color: var(--etms-primary); }
    small { display: block; margin-top: 4px; color: var(--etms-text-secondary); font-size: 0.8rem; }
    p { margin: 6px 0 0; color: var(--etms-text-muted); font-size: 0.86rem; line-height: 1.5; }
    .level { flex-shrink: 0; padding: 6px 12px; border-radius: 999px; background: var(--etms-tone-amber-bg); color: var(--etms-tone-amber-fg); font-size: 0.78rem; font-weight: 700; }
    .level-high .level { background: var(--etms-tone-red-bg); color: var(--etms-tone-red-fg); }
    @media (max-width: 768px) { :host { padding: 18px; } li { flex-direction: column; gap: 10px; } }`
})
export class AtRiskPanelComponent {
  private readonly dashboard = inject(DashboardService);
  readonly items = signal<TaskAtRisk[] | null>(null);
  readonly error = signal(false);
  readonly labels = RISK_LABELS;

  constructor() { void this.load(); }

  text(item: TaskAtRisk) { return suggestionText(item.reasons).join(' · '); }
  day(value: string) { return value.split('-').reverse().join('/'); }

  async load() {
    this.error.set(false);
    this.items.set(null);
    try { this.items.set(await this.dashboard.getAtRisk()); }
    catch { this.error.set(true); }
  }
}
