import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { beforeEach, describe, expect, it } from 'vitest';

import { InterDepartmentRequest } from '../../core/models/inter-department-request.model';
import { AuthService } from '../../core/services/auth.service';
import { InterDepartmentRequestComponent } from './inter-department-request.component';

const request = (extra: Partial<InterDepartmentRequest> = {}): InterDepartmentRequest => ({
  id: 'r1', code: 'IR-1', type: 'it-support', title: 'VPN bị ngắt', description: 'Mô tả', requesterDepartment: 'Kế toán', requesterDepartmentId: '3',
  requesterName: 'Đỗ Gia Linh', requesterUserId: 'u1', targetDepartment: 'CNTT', targetDepartmentId: '1', owner: null, ownerId: null,
  priority: 'medium', status: 'new', createdAt: '24/12/2026 09:28', updatedAt: null, receivedAt: null, closedAt: null, dueDate: '31/12/2026',
  sla: { policyKey: 'it-support', policyLabel: 'Hỗ trợ CNTT', targetHours: 24, warnHours: 6, startedAt: '', dueAt: '', remainingHours: 30, breached: false },
  formValues: {}, latestMessage: 'Mô tả', note: null, messages: [], canCoordinate: true, ...extra
});

describe('Inter-department requests', () => {
  let http: HttpTestingController;
  const route = { queryParamMap: new BehaviorSubject(convertToParamMap({})), snapshot: { queryParamMap: convertToParamMap({}) } };
  const visit = (query: Record<string, string>) => { route.snapshot.queryParamMap = convertToParamMap(query); route.queryParamMap.next(route.snapshot.queryParamMap); };
  const list = (item: InterDepartmentRequest) => http.expectOne((r) => r.method === 'GET' && r.url.endsWith('/inter-department-requests'))
    .flush({ items: [item], total: 1, page: 1, pageSize: 25 });

  beforeEach(() => {
    visit({});
    TestBed.configureTestingModule({ imports: [InterDepartmentRequestComponent], providers: [
      provideHttpClient(), provideHttpClientTesting(), provideRouter([]), { provide: ActivatedRoute, useValue: route },
      // Only what the sign-in API returns: no department code, name or request permissions.
      { provide: AuthService, useValue: { user: signal({ id: 'u1', username: 'linh', fullName: 'Đỗ Gia Linh', role: 'employee', departmentId: 3, isActive: true }) } }
    ] });
    http = TestBed.inject(HttpTestingController);
  });

  async function open(item: InterDepartmentRequest) {
    const fixture = TestBed.createComponent(InterDepartmentRequestComponent);
    http.expectOne((r) => r.url.endsWith('/department-options')).flush([{ id: '1', name: 'CNTT' }, { id: '3', name: 'Kế toán' }]);
    http.expectOne((r) => r.url.endsWith('/owner-options')).flush([]);
    http.expectOne((r) => r.url.endsWith('/sla-policies')).flush([]);
    list(item);
    await fixture.whenStable(); fixture.detectChanges();
    return { fixture, component: fixture.componentInstance, root: fixture.nativeElement as HTMLElement };
  }

  it('lets an ordinary employee open the form, with a deadline that is not in the past', async () => {
    const { component, root } = await open(request({ canCoordinate: false }));
    component.openCreateModal();
    expect(component.isCreateModalOpen()).toBe(true);
    expect(component.currentDepartmentName()).toBe('Kế toán');
    expect(new Date(component.createForm().dueDate).getTime()).toBeGreaterThan(Date.now());
    expect(root.querySelector('.priority-badge')!.textContent!.trim()).toBe('Trung bình');
    expect(root.querySelector('.card-actions')!.textContent).not.toContain('Tiếp nhận');
  });

  it('opens the request a notification points to, even when the list does not show it', async () => {
    visit({ requestId: 'r9' });
    const { component } = await open(request());
    http.expectOne((r) => r.url.endsWith('/inter-department-requests/r9')).flush(request({ id: 'r9', title: 'Phiếu cũ' }));
    await Promise.resolve(); await Promise.resolve();
    expect(component.selectedRequest()?.title).toBe('Phiếu cũ');
  });

  it('marks a request as due soon inside the warning time of its type, until it is finished', async () => {
    const sla = { ...request().sla, remainingHours: 6 };
    const { component, root } = await open(request({ sla }));
    expect(root.querySelector('.sla-badge')!.classList).toContain('is-warning');
    expect([component.isDueSoon(request()), component.isDueSoon(request({ sla, status: 'done' })), component.isDueSoon(request({ sla: { ...sla, breached: true } }))]).toEqual([false, false, false]);
  });

  it('lets only the requester correct a new request or withdraw it, with the original values in the form', async () => {
    const { component, root } = await open(request({ canCoordinate: false, note: 'Gấp', formValues: { 'Mô tả lỗi': 'Mất mạng' } }));
    expect(root.querySelector('.card-actions')!.textContent).toContain('Sửa phiếu');
    expect([component.canCorrect(request({ status: 'received' })), component.canWithdraw(request({ status: 'received' })), component.canWithdraw(request({ status: 'processing' })), component.canCorrect(request({ requesterUserId: 'u2' }))]).toEqual([false, true, false, false]);
    component.openCorrection(component.list.items()[0]);
    component.updateTextField('title', 'VPN phòng họp');
    void component.createRequest();
    const sent = http.expectOne((r) => r.method === 'PUT' && r.url.endsWith('/inter-department-requests/r1'));
    expect(sent.request.body).toEqual({ title: 'VPN phòng họp', description: 'Mô tả', priority: 'medium', dueDate: '2026-12-31', formValues: { 'Mô tả lỗi': 'Mất mạng' }, note: 'Gấp' });
    sent.flush(null);
  });

  it('sends chosen files after the request exists, and says when one did not arrive', async () => {
    const { component } = await open(request());
    component.openCreateModal(); component.updateTargetDepartment('1'); component.updateTextField('title', 'Mua dây'); component.updateTextField('description', 'Hai cuộn');
    component.files.set([new File(['a'], 'bao-gia.pdf')]);
    const done = component.createRequest();
    http.expectOne((r) => r.method === 'POST' && r.url.endsWith('/inter-department-requests')).flush({ id: 'r7' });
    await new Promise((resolve) => setTimeout(resolve));
    expect(component.saving()).toBe(true);
    http.expectOne((r) => r.method === 'POST' && r.url.endsWith('/inter-department-requests/r7/attachments')).flush(null, { status: 503, statusText: 'Unavailable' });
    await new Promise((resolve) => setTimeout(resolve)); list(request());
    await done;
    expect(component.isCreateModalOpen()).toBe(false); expect(component.saving()).toBe(false);
    expect(component.actionError()).toContain('Đã tạo phiếu, nhưng chưa tải lên được bao-gia.pdf');
  });

  it('does not report success or change the request until the server has confirmed', async () => {
    const { component } = await open(request());
    const pending = component.acknowledgeRequest(component.list.items()[0]);
    expect(component.saving()).toBe(true);
    expect(component.feedbackMessage()).toBe('');
    expect(component.list.items()[0].status).toBe('new');

    // A second click while saving sends nothing.
    await component.acknowledgeRequest(component.list.items()[0]);
    http.expectOne((r) => r.url.endsWith('/r1/acknowledge')).flush(null);
    await Promise.resolve(); await Promise.resolve(); await Promise.resolve();
    list(request({ status: 'received' }));
    await pending;
    expect(component.feedbackMessage()).toBe('Đã tiếp nhận phiếu.');
    expect(component.list.items()[0].status).toBe('received');
  });

  it('keeps the dialog, the draft and the old status when the server refuses', async () => {
    const { component } = await open(request({ status: 'processing', ownerId: 'u2' }));
    component.openStatusModal(component.list.items()[0]);
    expect(component.workflowStatusOptions().map((option) => option.value)).toEqual(['waiting-requester', 'waiting-target', 'done', 'rejected']);
    const saving = component.saveStatusUpdate();
    http.expectOne((r) => r.url.endsWith('/r1/status')).flush(null, { status: 409, statusText: 'Conflict' });
    await saving;
    expect(component.editingRequest()).not.toBeNull();
    expect(component.actionError()).toContain('Chưa lưu');
    expect(component.feedbackMessage()).toBe('');
    component.closeStatusModal();

    component.openDetail(component.list.items()[0]);
    component.messageDraft.set('Nội dung dài');
    const sending = component.addMessageToSelectedRequest();
    http.expectOne((r) => r.url.endsWith('/r1/messages')).error(new ProgressEvent('offline'));
    await sending;
    expect(component.messageDraft()).toBe('Nội dung dài');
    expect(component.actionError()).toContain('Chưa xác nhận được');
    http.verify();
  });
});