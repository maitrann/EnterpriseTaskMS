import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { TaskAuditTimelineComponent } from './task-audit-timeline.component';
import { AuditService } from '../../../../core/services/audit.service';
import { AuditPage, TaskTimelineEntry } from '../../../../core/models/audit.model';

const entry = (id: string, action: string, correlationId: string | null, extra: Partial<TaskTimelineEntry> = {}): TaskTimelineEntry => ({
  id, action, correlationId, createdAt: '2026-12-12T08:00:00Z', actorId: 'u1', actorName: 'Nguyễn An',
  entityName: 'task', entityId: 'task-a', oldValue: null, newValue: null, ...extra
});

const page = (items: TaskTimelineEntry[], totalItems: number, pageNo = 1): AuditPage<TaskTimelineEntry> =>
  ({ items, totalItems, page: pageNo, pageSize: 20, totalPages: Math.ceil(totalItems / 20) });

describe('Task audit timeline (P2-03)', () => {
  const api = { taskTimeline: vi.fn(), auditLogs: vi.fn() };

  beforeEach(() => {
    vi.resetAllMocks();
    TestBed.configureTestingModule({ imports: [TaskAuditTimelineComponent], providers: [{ provide: AuditService, useValue: api }] });
  });

  async function setup() {
    const fixture = TestBed.createComponent(TaskAuditTimelineComponent);
    fixture.componentRef.setInput('taskId', 'task-a');
    fixture.detectChanges();
    await settle(fixture);
    return fixture;
  }

  // The load starts from an effect; let its promise resolve, then render the signals.
  async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
    for (let i = 0; i < 3; i++) {
      await new Promise((resolve) => setTimeout(resolve, 0));
      await fixture.whenStable();
      fixture.detectChanges();
    }
  }

  it('groups entries of one request, renders Vietnamese labels and field changes as text', async () => {
    api.taskTimeline.mockResolvedValue(page([
      entry('1', 'task.status_changed', 'c1'),
      entry('2', 'task.assignment_added', 'c1'),
      entry('3', 'task.updated', 'c2', { oldValue: { title: 'Cũ' }, newValue: { title: '<b>Mới</b>' } })
    ], 3));
    const fixture = await setup();
    const el = fixture.nativeElement as HTMLElement;
    expect(api.taskTimeline).toHaveBeenCalledWith('task-a', 1, 20);
    expect(el.querySelectorAll('[data-testid="audit-group"]').length).toBe(2);
    expect(el.textContent).toContain('đổi trạng thái');
    expect(el.textContent).toContain('thêm người tham gia');
    expect(el.textContent).toContain('Tiêu đề: Cũ → <b>Mới</b>');
    expect(el.querySelector('b')).toBeNull();
    expect(el.querySelector('.audit-more')).toBeNull();
  });

  it('loads the next page on "Xem thêm" and appends it', async () => {
    api.taskTimeline
      .mockResolvedValueOnce(page([entry('1', 'task.created', 'c1')], 2))
      .mockResolvedValueOnce(page([entry('2', 'task.archived', 'c2')], 2, 2));
    const fixture = await setup();
    const more = (fixture.nativeElement as HTMLElement).querySelector('.audit-more') as HTMLButtonElement;
    expect(more.textContent).toContain('Xem thêm');
    await fixture.componentInstance.loadMore();
    await settle(fixture);
    expect(api.taskTimeline).toHaveBeenLastCalledWith('task-a', 2, 20);
    expect(fixture.componentInstance.entries().map((row) => row.id)).toEqual(['1', '2']);
    expect((fixture.nativeElement as HTMLElement).querySelector('.audit-more')).toBeNull();
  });

  it('shows an access message on 404 and an empty state when there is no history', async () => {
    api.taskTimeline.mockRejectedValue(new HttpErrorResponse({ status: 404 }));
    const denied = await setup();
    expect((denied.nativeElement as HTMLElement).textContent).toContain('không có quyền xem lịch sử');

    api.taskTimeline.mockResolvedValue(page([], 0));
    const empty = await setup();
    expect((empty.nativeElement as HTMLElement).textContent).toContain('Chưa có thay đổi nào');
  });
});
