import { AtRiskPanelComponent } from './at-risk-panel.component';
import { LoadingPanelComponent } from '../../shared/ui/loading-panel/loading-panel.component';
import { CommonModule, DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { RouterModule } from '@angular/router';

import { DashboardSummary } from '../../core/models/dashboard.model';
import { DashboardService } from '../../core/services/dashboard.service';
import { DepartmentService } from '../../core/services/department.service';

@Component({
  standalone: true,
  selector: 'app-dashboard',
  imports: [CommonModule, RouterModule, DatePipe, LoadingPanelComponent, AtRiskPanelComponent],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss'
})
export class DashboardComponent {
  private readonly dashboardService = inject(DashboardService);
  private readonly departmentService = inject(DepartmentService);

  readonly summary = signal<DashboardSummary | null>(null);
  readonly loading = signal(false);
  readonly error = signal('');

  readonly departmentLoad = this.departmentService.departmentCards;
  readonly departmentsLoading = this.departmentService.cardsLoading;
  readonly departmentsError = this.departmentService.cardsError;

  readonly kpis = computed(() => {
    const tasks = this.summary()?.tasks;
    if (!tasks) return [];

    return [
      { label: 'Tổng công việc', value: tasks.total, helper: 'Tất cả công việc bạn được xem', tone: 'blue' },
      { label: 'Đang mở', value: tasks.open, helper: 'Chưa hoàn thành, đóng hoặc hủy', tone: 'amber' },
      { label: 'Đã hoàn tất', value: tasks.completed, helper: 'Đã hoàn thành hoặc đã đóng', tone: 'emerald' },
      { label: 'Trễ hạn', value: tasks.overdue, helper: 'Đang mở và đã quá hạn', tone: 'red' }
    ];
  });

  readonly deadlineBuckets = computed(() => {
    const tasks = this.summary()?.tasks;
    if (!tasks) return [];

    return [
      { label: 'Trễ hạn', value: tasks.overdue, tone: 'overdue' },
      { label: 'Đến hạn trong 2 ngày tới', value: tasks.dueSoon, tone: 'warning' },
      { label: 'Còn thời gian hoặc chưa đặt hạn', value: tasks.onTrack, tone: 'normal' }
    ];
  });

  readonly spotlightTasks = computed(() => this.summary()?.spotlight ?? []);

  constructor() {
    void this.load();
    void this.loadDepartments();
  }

  async load() {
    this.loading.set(true);
    this.error.set('');
    try {
      this.summary.set(await this.dashboardService.getSummary());
    } catch {
      this.summary.set(null);
      this.error.set('Không thể tải số liệu công việc. Vui lòng thử lại.');
    } finally {
      this.loading.set(false);
    }
  }

  loadDepartments() {
    return this.departmentService.loadCards();
  }

  getPriorityLabel(priorityId: number | null) {
    switch (priorityId) {
      case 1:
        return 'Thấp';
      case 2:
        return 'Trung bình';
      case 3:
        return 'Cao';
      case 4:
        return 'Khẩn cấp';
      default:
        return 'Chưa chọn';
    }
  }
}