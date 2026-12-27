import { HttpErrorResponse } from '@angular/common/http';
import { Component, ElementRef, computed, inject, input, output, signal, viewChild } from '@angular/core';

import { AuthService } from '../../../../core/services/auth.service';
import { SavedTaskView, TaskBoardSettingsService, TaskFilters, sameFilters } from '../../../../core/services/task-board-settings.service';

/** One click to a filter people use often: three that everyone has, and the ones they saved. */
@Component({
  selector: 'app-task-views',
  standalone: true,
  templateUrl: './task-views.component.html',
  styleUrl: './task-views.component.scss'
})
export class TaskViewsComponent {
  private readonly service = inject(TaskBoardSettingsService);
  private readonly auth = inject(AuthService);
  private readonly nameBox = viewChild<ElementRef<HTMLInputElement>>('nameBox');

  readonly filters = input.required<TaskFilters>();
  /** An empty object clears the filters. */
  readonly apply = output<TaskFilters>();

  readonly saved = signal<SavedTaskView[]>([]);
  readonly naming = signal(false);
  readonly name = signal('');
  readonly busy = signal(false);
  readonly error = signal('');
  readonly removing = signal<SavedTaskView | null>(null);

  readonly standard = computed(() => [
    { name: 'Việc của tôi', icon: 'pi-user', filters: { assigneeId: `${this.auth.user()?.id ?? ''}` } as TaskFilters },
    { name: 'Đang trễ hạn', icon: 'pi-exclamation-triangle', filters: { due: 'overdue' } as TaskFilters },
    { name: 'Sắp đến hạn', icon: 'pi-clock', filters: { due: 'soon' } as TaskFilters }
  ].filter((view) => Object.values(view.filters).every(Boolean)));
  readonly canSave = computed(() => Object.keys(this.filters()).length > 0
    && ![...this.standard(), ...this.saved()].some((view) => sameFilters(view.filters, this.filters())));
  readonly replaces = computed(() => this.saved().some((view) => view.name.toLocaleLowerCase('vi') === this.name().trim().toLocaleLowerCase('vi')));

  constructor() { void this.load(); }

  private async load() {
    // Without the saved ones the page still works, so a failure stays quiet.
    try { this.saved.set(await this.service.getViews()); } catch { /* keep the standard views */ }
  }

  isActive(filters: TaskFilters) { return sameFilters(filters, this.filters()); }
  toggle(filters: TaskFilters) { this.apply.emit(this.isActive(filters) ? {} : filters); }

  startNaming() {
    this.name.set(''); this.error.set(''); this.naming.set(true);
    setTimeout(() => this.nameBox()?.nativeElement.focus());
  }

  async save() {
    const name = this.name().trim();
    if (!name || this.busy()) return;
    this.busy.set(true); this.error.set('');
    try {
      const view = await this.service.saveView(name, this.filters());
      this.saved.update((views) => views.some((item) => item.id === view.id) ? views.map((item) => item.id === view.id ? view : item) : [...views, view]);
      this.naming.set(false);
    } catch (error) {
      this.error.set(error instanceof HttpErrorResponse && error.status === 409
        ? 'Bạn đã lưu tối đa 20 bộ lọc. Hãy xóa bớt trước khi lưu thêm.' : 'Chưa lưu được bộ lọc. Vui lòng thử lại.');
    } finally { this.busy.set(false); }
  }

  async remove() {
    const view = this.removing();
    if (!view || this.busy()) return;
    this.busy.set(true); this.error.set('');
    try {
      await this.service.deleteView(view.id);
    } catch (error) {
      // Already gone, for example deleted in another tab.
      if (!(error instanceof HttpErrorResponse && error.status === 404)) {
        this.error.set('Chưa xóa được bộ lọc. Vui lòng thử lại.');
        return;
      }
    } finally { this.busy.set(false); }
    this.saved.update((views) => views.filter((item) => item.id !== view.id));
    this.removing.set(null);
  }
}
