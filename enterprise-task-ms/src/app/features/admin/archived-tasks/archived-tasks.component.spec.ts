import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expect, it, vi } from 'vitest';

import { TaskApiClient } from '../../../core/services/task-api.client';
import { ArchivedTasksComponent } from './archived-tasks.component';

it('restores a task, or explains next to it why that is not possible', async () => {
  const task = { id: 't1', code: 'CV-1', title: 'Việc cũ', departmentName: 'CNTT', statusId: 3, assigneeName: null, archivedAt: '2026-12-30T03:00:00Z', archivedByName: 'Trân' };
  const api = { getArchived: vi.fn().mockResolvedValue({ items: [task], total: 1, page: 1, pageSize: 25 }), restoreTask: vi.fn() };
  TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: TaskApiClient, useValue: api }] });
  const fixture = TestBed.createComponent(ArchivedTasksComponent), root = fixture.nativeElement as HTMLElement;
  const settle = async () => { await fixture.whenStable(); fixture.detectChanges(); };
  fixture.detectChanges(); await settle();
  api.restoreTask.mockRejectedValueOnce(new HttpErrorResponse({ status: 409, error: { type: 'restore:ParentArchived' } }));
  (root.querySelector('.row button') as HTMLButtonElement).click(); await settle(); await settle();
  expect(root.querySelector('.refusal')!.textContent).toContain('khôi phục công việc cha trước');
  api.getArchived.mockResolvedValue({ items: [], total: 0, page: 1, pageSize: 25 });
  (root.querySelector('.row button') as HTMLButtonElement).click(); await settle(); await settle();
  expect(root.querySelector('.saved-note')!.textContent).toContain('Đã khôi phục CV-1');
  expect(root.textContent).toContain('Chưa có công việc nào được lưu trữ');
});
