import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { API_BASE_URL } from '../constants/app.constants';
import { TaskApiClient } from './task-api.client';

describe('TaskApiClient wire contract', () => {
  let api: TaskApiClient;
  let http: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(TaskApiClient); http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  it('serializes bounded query arrays and reads the paged envelope with typed dates', async () => {
    const pending = api.getPage({ page: 2, pageSize: 10, search: 'Báo cáo %', statusIds: [1, 3], sort: 'dueDate', direction: 'asc' });
    const request = http.expectOne(r => r.url === `${API_BASE_URL}/tasks`);
    expect(request.request.params.getAll('statusIds')).toEqual(['1','3']);
    expect(request.request.params.get('search')).toBe('Báo cáo %');
    request.flush({ items: [{ id: 'id', code: 'CV', title: 'Có dấu', progress: 0, createdAt: '2026-10-21T00:00:00Z', dueDate: '2026-12-31', subtasks: [], extensionRequests: [] }], total: 31, page: 2, pageSize: 10 });
    const result = await pending;
    expect(result.total).toBe(31); expect(result.items[0].dueDate?.getDate()).toBe(31);
  });

  it('loads one task and converts nullable fields and local DateOnly values', async () => {
    const result = api.getTask('id');
    http.expectOne(`${API_BASE_URL}/tasks/id`).flush({ id: 'id', code: 'CV', title: 'Có dấu', progress: 0,
      startDate: '2026-10-21', dueDate: null, description: null, createdAt: '2026-10-20T08:00:00Z',
      subtasks: [], extensionRequests: [], collaboratorIds: [], watcherIds: [] });
    const task = await result;
    expect(task.startDate?.getDate()).toBe(21);
    expect(task.startDate?.getHours()).toBe(0);
    expect(task.dueDate).toBeUndefined();
    expect(task.description).toBeUndefined();
    expect(task.createdAt).toBeInstanceOf(Date);
  });

  it('waits for PUT acknowledgement and sends the typed update body', async () => {
    const payload = { title: 'Cập nhật', statusId: 1, progress: 25, expectedRevision: 0, dueDate: null, tags: ['Nhãn'] };
    const result = api.updateTask('id', payload);
    const request = http.expectOne(`${API_BASE_URL}/tasks/id`);
    expect(request.request.method).toBe('PUT'); expect(request.request.body).toEqual(payload);
    request.flush(null, { status: 204, statusText: 'No Content' });
    await result;
  });
});
