import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { TaskService } from '../../core/services/task.service';
import { ProjectComponent } from './project.component';

const project = (id: string, extra: object) => ({
  id, code: id.toUpperCase(), name: `Dự án ${id}`, createdAt: '2026-12-01',
  taskCount: 0, activeTasks: 0, completedTasks: 0, overdueTasks: 0, progress: null, ...extra
});
const task = { id: 't1', code: 'CV-1', title: 'Khảo sát', progress: 100, statusId: 6, createdAt: new Date() };

describe('Project screen', () => {
  const getPage = vi.fn();
  const listRevision = signal(0);
  let http: HttpTestingController;
  const flushList = () => http.expectOne((r) => r.url.endsWith('/projects')).flush({
    total: 2, page: 1, pageSize: 25,
    items: [project('crm', { taskCount: 140, activeTasks: 40, completedTasks: 98, overdueTasks: 3, progress: 76 }), project('moi', {})]
  });
  const text = (root: HTMLElement, selector: string) => root.querySelector(selector)!.textContent!.replace(/\s+/g, ' ');

  beforeEach(() => {
    getPage.mockReset();
    getPage.mockResolvedValue({ items: [task], total: 140, page: 1, pageSize: 100 });
    listRevision.set(0);
    TestBed.configureTestingModule({ imports: [ProjectComponent], providers: [
      provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
      { provide: TaskService, useValue: { getPage, listRevision, formOptions: signal({ users: [], departments: [] }), loadTaskDetail: vi.fn() } }
    ] });
    http = TestBed.inject(HttpTestingController);
  });

  async function open() {
    const fixture = TestBed.createComponent(ProjectComponent);
    fixture.detectChanges(); flushList();
    await fixture.whenStable(); fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges();
    return { fixture, root: fixture.nativeElement as HTMLElement };
  }

  it('shows the server figures, not an average of the loaded tasks, and asks for the tasks of the project', async () => {
    const { root } = await open();
    expect(text(root, '.project-row')).toContain('140 công việc · 76%');
    expect(text(root, '.project-kpis')).toContain('76%');
    expect(text(root, '.project-kpis')).toContain('98/140 đã hoàn tất');
    expect(getPage).toHaveBeenLastCalledWith(expect.objectContaining({ projectId: 'crm', pageSize: 100 }));
    expect(text(root, '.task-panel')).toContain('Đang hiện 1/140 công việc');
  });

  it('switches project, and does not show 0% for a project without tasks', async () => {
    const { fixture, root } = await open();
    getPage.mockResolvedValue({ items: [], total: 0, page: 1, pageSize: 100 });
    (root.querySelectorAll('.project-row')[1] as HTMLButtonElement).click();
    fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges();
    expect(getPage).toHaveBeenLastCalledWith(expect.objectContaining({ projectId: 'moi' }));
    expect(text(root, '.project-kpis')).toContain('Chưa có');
    expect(text(root, '.task-panel')).toContain('Dự án chưa có công việc');
  });

  it('reports a failed task load, and refreshes the figures after a saved change', async () => {
    getPage.mockRejectedValueOnce(new Error('offline'));
    const { fixture, root } = await open();
    expect(text(root, '.task-panel')).toContain('Không thể tải công việc của dự án');
    expect(text(root, '.task-panel')).not.toContain('Dự án chưa có công việc');
    listRevision.set(1); fixture.detectChanges(); flushList();
    await fixture.whenStable(); fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges();
    expect(text(root, '.task-panel')).toContain('Khảo sát');
  });
});