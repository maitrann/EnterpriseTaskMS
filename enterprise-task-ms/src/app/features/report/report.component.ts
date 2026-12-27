import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';

import { TaskReport, TaskReportFigures, TaskReportPeriod, TaskReportQuery } from '../../core/models/report.model';
import { AuthService } from '../../core/services/auth.service';
import { ReportService } from '../../core/services/report.service';
import { TaskService } from '../../core/services/task.service';
import { isoDay } from '../../core/utils/calendar';
import { LoadingPanelComponent } from '../../shared/ui/loading-panel/loading-panel.component';

const MAX_DAYS = 366;
const isDay = (value: string | null): value is string => /^\d{4}-\d{2}-\d{2}$/.test(value ?? '');

@Component({
  selector: 'app-report',
  standalone: true,
  imports: [LoadingPanelComponent],
  templateUrl: './report.component.html',
  styleUrl: './report.component.scss'
})
export class ReportComponent {
  private readonly service = inject(ReportService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly departments = computed(() => this.tasks.formOptions().departments);
  private readonly tasks = inject(TaskService);

  /** Managers see other departments only through the tasks they are on. */
  readonly partial = computed(() => !this.auth.isAdmin() && !this.auth.hasRoleCode('director'));
  private readonly auth = inject(AuthService);

  readonly query = signal<TaskReportQuery>(this.preset('weeks'));
  readonly report = signal<TaskReport | null>(null);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly exporting = signal(false);
  readonly exportError = signal('');
  private ticket = 0;

  readonly presets = [
    { key: 'month', label: 'Tháng này' }, { key: 'weeks', label: '12 tuần gần nhất' },
    { key: 'quarter', label: 'Quý này' }, { key: 'year', label: 'Năm nay' }
  ] as const;
  readonly activePreset = computed(() => this.presets.find(({ key }) => {
    const range = this.preset(key);
    return range.from === this.query().from && range.to === this.query().to;
  })?.key);
  /** Said before asking the server, which applies the same limits. */
  readonly invalid = computed(() => {
    const { from, to } = this.query();
    if (from > to) return 'Ngày bắt đầu phải trước ngày kết thúc.';
    return Math.round((Date.parse(to) - Date.parse(from)) / 86_400_000) >= MAX_DAYS ? 'Mỗi báo cáo xem tối đa một năm.' : '';
  });

  readonly cards = computed(() => {
    const totals = this.report()?.totals;
    if (!totals) return [];
    return [
      { label: 'Tạo mới', value: `${totals.created}`, helper: 'Trong khoảng đã chọn', icon: 'pi-plus-circle', tone: 'blue' },
      { label: 'Hoàn thành', value: `${totals.completed}`, helper: totals.noDeadline ? `${totals.noDeadline} việc không có hạn` : 'Trong khoảng đã chọn', icon: 'pi-check-circle', tone: 'green' },
      { label: 'Hoàn thành đúng hạn', value: this.rate(totals), helper: `${totals.onTime} đúng hạn, ${totals.late} trễ`, icon: 'pi-clock', tone: 'violet' },
      { label: 'Đang trễ hạn', value: `${totals.overdue}`, helper: `Hôm nay, trên ${totals.open} việc đang mở`, icon: 'pi-exclamation-triangle', tone: totals.overdue ? 'red' : 'green' }
    ];
  });
  readonly peak = computed(() => Math.max(1, ...(this.report()?.trend ?? []).flatMap((item) => [item.created, item.completed])));
  readonly nothing = computed(() => {
    const totals = this.report()?.totals;
    return !!totals && !totals.created && !totals.completed && !totals.open;
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => ++this.ticket);
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      const from = params.get('from'), to = params.get('to');
      this.query.set({ ...(isDay(from) && isDay(to) ? { from, to } : this.preset('weeks')), departmentId: params.get('departmentId') });
      void this.load();
    });
  }

  async load() {
    const ticket = ++this.ticket;
    this.error.set('');
    this.exportError.set('');
    if (this.invalid()) { this.report.set(null); this.loading.set(false); return; }
    this.loading.set(true);
    try {
      const report = await this.service.getTaskReport(this.query());
      if (ticket === this.ticket) this.report.set(report);
    } catch {
      if (ticket === this.ticket) { this.report.set(null); this.error.set('Không tải được báo cáo. Vui lòng thử lại.'); }
    } finally {
      if (ticket === this.ticket) this.loading.set(false);
    }
  }

  async download() {
    if (this.exporting() || this.invalid()) return;
    const query = this.query();
    this.exporting.set(true);
    this.exportError.set('');
    try {
      const url = URL.createObjectURL(await this.service.exportTaskReport(query));
      const link = document.createElement('a');
      link.href = url;
      link.download = `bao-cao-cong-viec-${query.from}-den-${query.to}.xlsx`;
      link.click();
      setTimeout(() => URL.revokeObjectURL(url), 10_000);
    } catch {
      this.exportError.set('Không xuất được tệp Excel. Vui lòng thử lại.');
    } finally { this.exporting.set(false); }
  }

  change(changes: Partial<TaskReportQuery>) {
    // A cleared date box says nothing; keep the last complete range.
    if (changes.from === '' || changes.to === '') return;
    const { from, to } = { ...this.query(), ...changes };
    void this.router.navigate([], { relativeTo: this.route, queryParams: { ...changes, from, to }, queryParamsHandling: 'merge' });
  }
  usePreset(key: (typeof this.presets)[number]['key']) { this.change(this.preset(key)); }

  private preset(key: 'month' | 'weeks' | 'quarter' | 'year'): TaskReportQuery {
    const now = new Date();
    const start = {
      month: new Date(now.getFullYear(), now.getMonth(), 1),
      // Whole weeks: the current one and the eleven before it.
      weeks: new Date(now.getFullYear(), now.getMonth(), now.getDate() - (now.getDay() + 6) % 7 - 77),
      quarter: new Date(now.getFullYear(), Math.floor(now.getMonth() / 3) * 3, 1),
      year: new Date(now.getFullYear(), 0, 1)
    }[key];
    return { from: isoDay(start), to: isoDay(now) };
  }

  rate(figures: TaskReportFigures) { return figures.onTimeRate === null ? 'Chưa có' : `${figures.onTimeRate}%`; }
  height(value: number) { return (value / this.peak()) * 100; }
  shortDay(day: string) { return day.slice(5).split('-').reverse().join('/'); }
  periodLabel(item: TaskReportPeriod) {
    return this.report()?.interval === 'month' ? `Tháng ${Number(item.start.slice(5, 7))}/${item.start.slice(0, 4)}` : `Từ ${this.shortDay(item.start)} đến ${this.shortDay(item.end)}`;
  }
  axisLabel(item: TaskReportPeriod) { return this.report()?.interval === 'month' ? `T${Number(item.start.slice(5, 7))}` : this.shortDay(item.start); }
}