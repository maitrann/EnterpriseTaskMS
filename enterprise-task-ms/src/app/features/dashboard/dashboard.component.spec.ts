import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import { API_BASE_URL } from '../../core/constants/app.constants';
import { DashboardSummary } from '../../core/models/dashboard.model';
import { DepartmentComponent } from '../department/department.component';
import { DashboardComponent } from './dashboard.component';

const summary: DashboardSummary = {
  today: '2026-12-26',
  tasks: { total: 143, open: 120, completed: 20, cancelled: 3, overdue: 7, dueSoon: 4, onTrack: 109 },
  spotlight: [{ id: 'aaaa', code: 'CV-9', title: 'Đối soát công nợ', description: null, priorityId: 4, progress: 40, dueDate: '2026-12-20', isOverdue: true }]
};
const cards = [
  { id: 3, name: 'Kế toán', description: '', members: 4, activeTasks: 8, completedTasks: 2, overdueTasks: 2, lead: 'Trần Hà', onTimeRate: 75, tone: 'amber' },
  { id: 9, name: 'Pháp chế', description: '', members: 1, activeTasks: 0, completedTasks: 0, overdueTasks: 0, lead: 'Chưa phân công', onTimeRate: null, tone: 'blue' }
];

const risks = [{ id: 'bbbb', code: 'CV-12', title: 'Lắp mạng tầng 4', dueDate: '2026-12-30', progress: 10, assigneeName: null, level: 'high',
  reasons: [{ code: 'behind', value: 60 }, { code: 'unassigned', value: null }] }];

describe('Server-side dashboard', () => {
  let http: HttpTestingController;
  const flush = (path: string, body: object | null, failed = false) => {
    const request = http.expectOne(`${API_BASE_URL}/${path}`);
    if (failed) request.flush(null, { status: 500, statusText: 'Server error' }); else request.flush(body);
  };
  const text = (root: HTMLElement) => root.textContent!.replace(/\s+/g, ' ');

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [DashboardComponent, DepartmentComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])]
    });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  function open<T>(component: new () => T) {
    const fixture = TestBed.createComponent(component);
    flush('departments/options', []);
    return { fixture, root: fixture.nativeElement as HTMLElement,
      settle: async () => { await fixture.whenStable(); fixture.detectChanges(); } };
  }

  it('shows the figures of the server, not a sum of loaded rows', async () => {
    const { root, settle } = open(DashboardComponent); flush('tasks/risks', risks);
    flush('dashboard/summary', summary); flush('departments/cards', cards);
    await settle();
    expect([...root.querySelectorAll('.kpi-grid strong')].map((node) => node.textContent)).toEqual(['143', '120', '20', '7']);
    expect([...root.querySelectorAll('.bucket-item strong')].map((node) => node.textContent)).toEqual(['7', '4', '109']);
    expect(root.querySelector('.spotlight-card .task-id')!.getAttribute('href')).toBe('/tasks?taskId=aaaa');
    expect(text(root)).toContain('20/12/2026');
    const risk = root.querySelector('app-at-risk-panel')!;
    expect(risk.querySelector('a')!.getAttribute('href')).toBe('/tasks?taskId=bbbb');
    expect(text(risk as HTMLElement)).toContain('Chưa có người xử lý · hạn 30/12/2026 · xong 10%');
    expect(text(risk as HTMLElement)).toContain('Đã qua 60% thời gian mà tiến độ chưa theo kịp · Chưa có người xử lýNguy cơ trễ cao');
    expect([...root.querySelectorAll('.department-rate')].map((node) => node.textContent!.trim())).toEqual(['75% đúng hạn', 'Chưa có hạn']);
  });

  it('reports a failed load without any figure, then recovers on retry', async () => {
    const { root, settle } = open(DashboardComponent); flush('tasks/risks', risks);
    flush('dashboard/summary', null, true); flush('departments/cards', null, true);
    await settle();
    expect(root.querySelectorAll('[role="alert"]')).toHaveLength(2);
    expect(root.querySelectorAll('.kpi-grid, .bucket-item, .department-row, .spotlight-card')).toHaveLength(0);
    root.querySelector<HTMLButtonElement>('[role="alert"] button')!.click();
    flush('dashboard/summary', summary);
    await settle();
    expect(root.querySelector('.kpi-grid strong')!.textContent).toBe('143');
    expect(root.querySelectorAll('[role="alert"]')).toHaveLength(1);
  });

  it('department screen uses the same real cards and hides totals when they cannot be loaded', async () => {
    const { root, settle, fixture } = open(DepartmentComponent);
    flush('departments/cards', cards);
    await settle();
    expect(root.querySelectorAll('.department-card')).toHaveLength(2);
    expect(text(root)).not.toContain('dữ liệu mẫu để');
    void fixture.componentInstance.load();
    flush('departments/cards', null, true);
    await settle();
    expect(root.querySelectorAll('.department-card, .summary-strip')).toHaveLength(0);
    expect(root.querySelector('[role="alert"]')).toBeTruthy();
  });
});