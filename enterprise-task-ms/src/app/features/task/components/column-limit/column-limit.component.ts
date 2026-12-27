import { Component, ElementRef, computed, input, output, signal, viewChild } from '@angular/core';

import { ColumnLimit } from '../../../../core/services/task-board-settings.service';

/** How full a column is compared with what the department wants, and the box to change that number. */
@Component({
  selector: 'app-column-limit',
  standalone: true,
  template: `
    @if (editing()) {
      <form (submit)="$event.preventDefault(); submit(box.value)">
        <label>Tối đa <input #box type="number" min="1" max="500" step="1" required [value]="limit()?.maxTasks ?? ''" (keydown.escape)="editing.set(false)" /> việc</label>
        <button type="submit">Lưu</button>
        @if (limit()) { <button type="button" (click)="submit('')">Bỏ giới hạn</button> }
        <button type="button" class="muted" (click)="editing.set(false)">Hủy</button>
      </form>
    } @else {
      @if (limit(); as item) { <span class="state" [class.full]="state() === 'full'" [class.over]="state() === 'over'">{{ text() }}</span> }
      @if (canEdit()) { <button type="button" [attr.aria-label]="'Đặt giới hạn cho cột ' + column()" (click)="edit()">{{ limit() ? 'Sửa' : 'Đặt giới hạn' }}</button> }
    }
  `,
  styles: [`
    :host { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; margin-top: 8px; font-size: 0.76rem; }
    form { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; }
    label { color: var(--etms-text-muted); font-weight: 600; }
    input { width: 58px; min-height: 30px; padding: 0 6px; border: 1px solid var(--etms-border-strong); border-radius: 8px; background: var(--etms-surface); color: var(--etms-text-primary); }
    button { min-height: 28px; padding: 0 6px; border-radius: 6px; background: transparent; color: var(--etms-primary); font-size: 0.76rem; font-weight: 700; cursor: pointer; }
    button:hover { background: var(--etms-surface); }
    .muted { color: var(--etms-text-secondary); }
    .state { padding: 3px 9px; border-radius: 999px; background: var(--etms-surface); color: var(--etms-text-muted); font-weight: 700; }
    .state.full { color: var(--etms-tone-amber-fg); }
    .state.over { background: var(--etms-tone-red-fg); color: var(--etms-surface); }
  `]
})
export class ColumnLimitComponent {
  readonly column = input.required<string>();
  readonly limit = input<ColumnLimit>();
  readonly canEdit = input(false);
  readonly save = output<number | null>();
  readonly editing = signal(false);
  private readonly box = viewChild<ElementRef<HTMLInputElement>>('box');

  readonly state = computed(() => {
    const limit = this.limit();
    return !limit || limit.current < limit.maxTasks ? 'free' : limit.current === limit.maxTasks ? 'full' : 'over';
  });
  readonly text = computed(() => {
    const limit = this.limit()!;
    const count = `${limit.current}/${limit.maxTasks} việc`;
    return this.state() === 'over' ? `${count}, quá ${limit.current - limit.maxTasks}` : this.state() === 'full' ? `${count}, đã đủ` : count;
  });

  edit() { this.editing.set(true); setTimeout(() => this.box()?.nativeElement.focus()); }
  /** An empty value removes the limit. */
  submit(value: string) {
    const max = value === '' ? null : Number(value);
    if (max !== null && (!Number.isInteger(max) || max < 1 || max > 500)) return;
    this.editing.set(false);
    this.save.emit(max);
  }
}
