import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AuthService } from '../../../../core/services/auth.service';
import { TaskBoardSettingsService, TaskFilters } from '../../../../core/services/task-board-settings.service';
import { TaskViewsComponent } from './task-views.component';

describe('TaskViewsComponent', () => {
  const service = { getViews: vi.fn(), saveView: vi.fn(), deleteView: vi.fn() };
  const saved = { id: 'v1', name: 'Việc trễ Marketing', filters: { due: 'overdue', departmentId: '4' } };

  const setup = async (filters: TaskFilters) => {
    TestBed.configureTestingModule({ imports: [TaskViewsComponent], providers: [
      { provide: TaskBoardSettingsService, useValue: service }, { provide: AuthService, useValue: { user: signal({ id: 'me' }) } }] });
    const fixture = TestBed.createComponent(TaskViewsComponent);
    fixture.componentRef.setInput('filters', filters);
    const applied: TaskFilters[] = [];
    fixture.componentInstance.apply.subscribe((value) => applied.push(value));
    fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges();
    return { fixture, page: fixture.componentInstance, root: fixture.nativeElement as HTMLElement, applied };
  };
  beforeEach(() => { vi.resetAllMocks(); service.getViews.mockResolvedValue([saved]); });

  it('applies a view, and clears it when it is already on', async () => {
    const { fixture, page, root, applied } = await setup({});
    expect([...root.querySelectorAll('.chip')].map((item) => item.textContent?.trim())).toEqual(['Việc của tôi', 'Đang trễ hạn', 'Sắp đến hạn', 'Việc trễ Marketing']);
    expect(page.canSave()).toBe(false);
    (root.querySelector('.saved button') as HTMLButtonElement).click();
    fixture.componentRef.setInput('filters', { departmentId: '4', due: 'overdue' }); fixture.detectChanges();
    expect(root.querySelector('.saved')?.classList).toContain('active');
    expect(page.canSave()).toBe(false);
    (root.querySelector('.saved button') as HTMLButtonElement).click();
    expect(applied).toEqual([saved.filters, {}]);
  });

  it('saves what is on now, says when a name will be replaced, and explains a full list', async () => {
    const { page } = await setup({ tag: 'Khách hàng' });
    expect(page.canSave()).toBe(true);
    page.startNaming(); page.name.set(' việc trễ marketing ');
    expect(page.replaces()).toBe(true);
    service.saveView.mockResolvedValueOnce({ ...saved, filters: { tag: 'Khách hàng' } });
    await page.save();
    expect(service.saveView).toHaveBeenCalledWith('việc trễ marketing', { tag: 'Khách hàng' });
    expect([page.saved().length, page.naming(), page.canSave()]).toEqual([1, false, false]);

    page.startNaming(); page.name.set('Mới');
    service.saveView.mockRejectedValueOnce(new HttpErrorResponse({ status: 409 }));
    await page.save();
    expect([page.naming(), page.error()]).toEqual([true, 'Bạn đã lưu tối đa 20 bộ lọc. Hãy xóa bớt trước khi lưu thêm.']);
  });

  it('deletes only after a question, and keeps the view when the server cannot be reached', async () => {
    const { page } = await setup({});
    await page.remove();
    expect(service.deleteView).not.toHaveBeenCalled();
    page.removing.set(saved);
    service.deleteView.mockRejectedValueOnce(new HttpErrorResponse({ status: 0 }));
    await page.remove();
    expect([page.saved().length, page.busy()]).toEqual([1, false]);
    service.deleteView.mockResolvedValueOnce(undefined);
    await page.remove();
    expect([page.saved().length, page.removing()]).toEqual([0, null]);
  });
});
