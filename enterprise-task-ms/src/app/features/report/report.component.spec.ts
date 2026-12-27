import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AuthService } from '../../core/services/auth.service';
import { ReportService } from '../../core/services/report.service';
import { TaskService } from '../../core/services/task.service';
import { ReportComponent } from './report.component';

const totals = { created: 5, completed: 4, onTime: 1, late: 2, noDeadline: 1, open: 4, overdue: 1, onTimeRate: 33 };
const report = {
  from: '2026-03-02', to: '2026-03-15', today: '2026-03-15', interval: 'week', totals,
  trend: [{ start: '2026-03-02', end: '2026-03-08', created: 4, completed: 2 }, { start: '2026-03-09', end: '2026-03-15', created: 1, completed: 2 }],
  departments: [{ id: '1', name: 'Marketing', departmentName: null, figures: { ...totals, onTimeRate: null } }], people: []
};

describe('ReportComponent', () => {
  const service = { getTaskReport: vi.fn(), exportTaskReport: vi.fn() };
  const navigate = vi.fn();
  let params: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

  const create = async (query: Record<string, string>) => {
    params = new BehaviorSubject(convertToParamMap(query));
    TestBed.configureTestingModule({ imports: [ReportComponent], providers: [
      { provide: ReportService, useValue: service }, { provide: AuthService, useValue: { isAdmin: () => false, hasRoleCode: () => false } }, { provide: Router, useValue: { navigate } },
      { provide: ActivatedRoute, useValue: { queryParamMap: params } }, { provide: TaskService, useValue: { formOptions: signal({ departments: [{ id: 1, label: 'Marketing' }] }) } }] });
    const fixture = TestBed.createComponent(ReportComponent);
    await vi.waitFor(() => expect(fixture.componentInstance.loading()).toBe(false));
    fixture.detectChanges();
    return { fixture, page: fixture.componentInstance, root: fixture.nativeElement as HTMLElement };
  };
  beforeEach(() => { vi.resetAllMocks(); service.getTaskReport.mockResolvedValue(report); });

  it('asks for the period in the address and shows the figures', async () => {
    const { page, root } = await create({ from: '2026-03-02', to: '2026-03-15', departmentId: '1' });
    expect(service.getTaskReport).toHaveBeenCalledExactlyOnceWith({ from: '2026-03-02', to: '2026-03-15', departmentId: '1' });
    expect(root.querySelector('.cards')?.textContent).toContain('33%');
    expect(root.querySelector('tbody')?.textContent).toContain('Chưa có');
    expect([page.height(4), page.height(1)]).toEqual([100, 25]);
  });

  it('explains an impossible range without asking the server', async () => {
    const { page, root } = await create({ from: '2026-03-15', to: '2026-03-02' });
    expect(service.getTaskReport).not.toHaveBeenCalled();
    expect(root.querySelector('[role="alert"]')?.textContent).toContain('trước ngày kết thúc');
    params.next(convertToParamMap({ from: '2025-01-01', to: '2026-01-02' }));
    expect(page.invalid()).toContain('một năm');
    page.change({ from: '' });
    expect(navigate).not.toHaveBeenCalled();
  });

  it('says so when the report or the file cannot be fetched', async () => {
    const { page } = await create({ from: '2026-03-02', to: '2026-03-15' });
    service.exportTaskReport.mockRejectedValue(new Error('offline'));
    await page.download();
    expect([page.exportError(), page.exporting()]).toEqual(['Không xuất được tệp Excel. Vui lòng thử lại.', false]);
    service.getTaskReport.mockRejectedValue(new Error('offline'));
    await page.load();
    expect([page.report(), page.error()]).toEqual([null, 'Không tải được báo cáo. Vui lòng thử lại.']);
  });
});