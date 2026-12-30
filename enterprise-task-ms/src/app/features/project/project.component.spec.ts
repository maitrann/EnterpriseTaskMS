import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { TaskService } from '../../core/services/task.service';
import { ProjectFormComponent } from './project-form.component';
import { ProjectComponent } from './project.component';

const project = (id: string, extra: object) => ({
  id, code: id.toUpperCase(), name: `Dự án ${id}`, createdAt: '2026-12-01',
  taskCount: 0, activeTasks: 0, completedTasks: 0, overdueTasks: 0, progress: null, members: [], canEdit: false, revision: '1', ...extra
});
const task = { id: 't1', code: 'CV-1', title: 'Khảo sát', progress: 100, statusId: 6, createdAt: new Date() };

describe('Project screen', () => {
  const getPage = vi.fn();
  const listRevision = signal(0);
  let http: HttpTestingController;
  const flushList = () => http.match((r) => r.url.endsWith('/projects')).forEach((r) => r.flush({
    total: 2, page: 1, pageSize: 25,
    items: [project('crm', { taskCount: 140, activeTasks: 40, completedTasks: 98, overdueTasks: 3, progress: 76 }), project('moi', {})]
  }));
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

  it('creates and changes projects for those the server lets, and explains a refusal', async () => {
    const { fixture, root } = await open();
    const settle = async () => { fixture.detectChanges(); await new Promise((done) => setTimeout(done)); await fixture.whenStable(); fixture.detectChanges(); };
    expect(root.querySelector('.create-project')).toBeNull();
    http.expectOne((r) => r.url.endsWith('/projects/permissions')).flush({ canCreate: true });
    await settle();
    (root.querySelector('.create-project') as HTMLButtonElement).click(); await settle();
    expect(text(root, '.modal-footer')).toContain('Nhập tên dự án.');
    const form = fixture.debugElement.query((node) => node.name === 'app-project-form').componentInstance as ProjectFormComponent;
    form.set('name', ' Trang tuyển dụng '); form.set('departmentId', 4); await settle();
    void form.save();
    const refused = http.expectOne((r) => r.method === 'POST' && r.url.endsWith('/projects'));
    expect(refused.request.body).toMatchObject({ code: null, name: 'Trang tuyển dụng', departmentId: 4, status: 'planning', memberIds: [], expectedRevision: null });
    refused.flush({ type: 'project:CodeTaken' }, { status: 409, statusText: 'Conflict' }); await settle();
    expect(text(root, '.modal-footer')).toContain('Mã dự án này đã được dùng');
    void form.save();
    http.expectOne((r) => r.method === 'POST').flush({ id: 'moi' }); await settle();
    http.match((r) => r.method === 'GET' && r.url.endsWith('/projects')).forEach((r) => r.flush({ total: 1, page: 1, pageSize: 25, items: [project('moi', { canEdit: true, status: 'on_hold', ownerName: 'Lê Thu Hà' })] }));
    await settle(); await settle();
    expect(root.querySelector('app-project-form')).toBeNull();
    expect(text(root, '.saved-note')).toContain('Đã tạo dự án.');
    expect(text(root, '.detail-header')).toContain('Tạm dừng');
    expect(text(root, '.detail-header')).toContain('Sửa dự án');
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