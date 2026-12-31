import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AdminAuditComponent, messageFor } from './admin-audit.component';
import { AuditService, changeLines, groupTimeline, toParams } from '../../../core/services/audit.service';
import { AuditLogEntry } from '../../../core/models/audit.model';

const row: AuditLogEntry = {
  id: 'a1', createdAt: '2026-12-12T08:00:00Z', actorId: 'u1', actorName: 'Quản trị', action: 'user.locked',
  entityName: 'user', entityId: 'u2', correlationId: 'c1', oldValue: { isActive: true }, newValue: { isActive: false },
  taskId: null, departmentId: 1, relatedDepartmentId: null, ipAddress: '203.0.113.7', userAgent: 'Mozilla/5.0'
};

describe('Admin audit log (P2-03)', () => {
  const api = { auditLogs: vi.fn(), taskTimeline: vi.fn() };

  beforeEach(() => {
    vi.resetAllMocks();
    TestBed.configureTestingModule({ imports: [AdminAuditComponent], providers: [{ provide: AuditService, useValue: api }] });
  });

  it('sends only filled filters with an inclusive range of Vietnamese days and shows rows', async () => {
    api.auditLogs.mockResolvedValue({ items: [row], totalItems: 1, page: 1, pageSize: 20, totalPages: 1 });
    const component = TestBed.createComponent(AdminAuditComponent).componentInstance;
    component.action = 'user.';
    component.fromDate = '2026-12-01';
    component.toDate = '2026-12-12';
    await component.search();
    expect(api.auditLogs).toHaveBeenCalledWith(expect.objectContaining({
      action: 'user.', from: '2026-11-30T17:00:00.000Z', to: '2026-12-12T16:59:59.999Z', page: 1, pageSize: 20
    }));
    expect(component.rows()).toEqual([row]);
    expect(component.totalItems()).toBe(1);
  });

  it('rejects an inverted date range locally without calling the API', async () => {
    const component = TestBed.createComponent(AdminAuditComponent).componentInstance;
    component.fromDate = '2026-12-12';
    component.toDate = '2026-12-01';
    await component.search();
    expect(api.auditLogs).not.toHaveBeenCalled();
    expect(component.error()).toContain('Ngày bắt đầu');
  });

  it('maps 403 and 400 responses to clear Vietnamese messages', async () => {
    api.auditLogs.mockRejectedValue(new HttpErrorResponse({ status: 403 }));
    const component = TestBed.createComponent(AdminAuditComponent).componentInstance;
    await component.search();
    expect(component.error()).toContain('không có quyền');
    expect(component.rows()).toEqual([]);
    expect(messageFor(new HttpErrorResponse({ status: 400 }))).toContain('92 ngày');
  });
});

describe('Audit helpers', () => {
  it('builds query parameters without empty filters', () => {
    const params = toParams({ action: ' task. ', entityName: '', page: 2, pageSize: 50 });
    expect(params.get('action')).toBe('task.');
    expect(params.has('entityName')).toBe(false);
    expect(params.get('page')).toBe('2');
  });

  it('shows names instead of codes, and only what changed', () => {
    const lines = (entityName: string, oldValue: Record<string, unknown> | null, newValue: Record<string, unknown>) =>
      changeLines({ id: '1', createdAt: '', actorId: null, actorName: null, action: '', entityName, entityId: 't', correlationId: null, oldValue, newValue });
    expect(lines('task', { status_id: 3 }, { status_id: 4 })).toEqual(['Trạng thái: Đang xử lý → Chờ xác nhận']);
    expect(lines('task', { priority_id: 2, due_date: '2026-12-01' }, { priority_id: 4, due_date: null })).toEqual(['Ưu tiên: Trung bình → Khẩn cấp', 'Hạn chót: 01/12/2026 → —']);
    expect(lines('subtask', { title: 'A', status: 'todo', progress: 0 }, { title: 'A', status: 'done', progress: 100 }))
      .toEqual(['Trạng thái: Chưa làm → Đã xong', 'Tiến độ: 0% → 100%']);
    expect(lines('inter_request', { status: 'processing', ownerId: 'x' }, { status: 'waiting-requester', ownerId: 'y' }))
      .toEqual(['Trạng thái: Đang xử lý → Chờ bên gửi phản hồi', 'Người xử lý: đã thay đổi']);
    expect(lines('user', null, { roleId: 3, roleCode: 'manager' })).toEqual(['Vai trò: Trưởng phòng']);
  });

  it('never merges entries without a correlation id', () => {
    const base = { createdAt: '', actorId: null, actorName: null, entityName: 'task', entityId: 't', oldValue: null, newValue: null };
    const groups = groupTimeline([
      { ...base, id: '1', action: 'a', correlationId: null },
      { ...base, id: '2', action: 'b', correlationId: null },
      { ...base, id: '3', action: 'c', correlationId: 'x' },
      { ...base, id: '4', action: 'd', correlationId: 'x' }
    ]);
    expect(groups.map((group) => group.entries.length)).toEqual([1, 1, 2]);
  });
});
