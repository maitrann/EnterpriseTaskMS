import { ListPage } from '../models/list-page.model';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL } from '../constants/app.constants';
import {
  CreateInterDepartmentRequest,
  InterDepartmentRequest,
  REQUEST_STATUS_LABELS,
  RequestDepartmentRef,
  RequestOwnerRef,
  RequestSlaPolicy,
  RequestStatus,
  RequestType
} from '../models/inter-department-request.model';

/** id: of a new request. */
export type RequestActionResult = { success: boolean; message: string; id?: string };

@Injectable({ providedIn: 'root' })
export class InterDepartmentRequestService {
  readonly departmentOptions = signal<RequestDepartmentRef[]>([]);
  readonly ownerOptions = signal<RequestOwnerRef[]>([]);
  private readonly http = inject(HttpClient);
  readonly slaPolicies = signal<RequestSlaPolicy[]>([]);
  /** One action at a time: a second click must not send the same change twice. */
  readonly saving = signal(false);
  readonly optionsError = signal('');

  readonly requestTypeOptions = computed(() =>
    this.slaPolicies().map((policy) => ({
      value: policy.key,
      label: policy.label,
      description: `${policy.targetHours}h SLA`,
      groupLabel: 'Loại yêu cầu'
    }))
  );

  readonly statusOptions = (Object.keys(REQUEST_STATUS_LABELS) as RequestStatus[]).map((value) => ({
    value,
    label: REQUEST_STATUS_LABELS[value]
  }));

  constructor() {
    void this.loadOptions();
  }

  async loadOptions() {
    this.optionsError.set('');
    const base = `${API_BASE_URL}/inter-department-requests`;
    try {
      const [departments, owners, policies] = await Promise.all([
        firstValueFrom(this.http.get<RequestDepartmentRef[]>(`${base}/department-options`)),
        firstValueFrom(this.http.get<RequestOwnerRef[]>(`${base}/owner-options`)),
        firstValueFrom(this.http.get<RequestSlaPolicy[]>(`${base}/sla-policies`))
      ]);
      this.departmentOptions.set(departments); this.ownerOptions.set(owners); this.slaPolicies.set(policies);
    } catch {
      this.departmentOptions.set([]); this.ownerOptions.set([]); this.slaPolicies.set([]);
      this.optionsError.set('Không thể tải danh mục phòng ban, người xử lý và loại yêu cầu.');
    }
  }

  /** One request, wherever it is in the list. Rejects when it is gone or not visible to this user. */
  getRequest(id: string) {
    return firstValueFrom(this.http.get<InterDepartmentRequest>(`${API_BASE_URL}/inter-department-requests/${encodeURIComponent(id)}`));
  }

  createRequest(payload: CreateInterDepartmentRequest) {
    // The server fills in the requester and their department from the session.
    return this.send('', {
      type: payload.type,
      title: payload.title.trim(),
      description: payload.description.trim(),
      targetDepartmentId: Number(payload.targetDepartmentId),
      priority: payload.priority,
      dueDate: payload.dueDate,
      formValues: this.normalizeFormValues(payload.formValues),
      note: payload.note.trim() || null
    }, 'Đã tạo phiếu yêu cầu.');
  }

  /** Type and receiving department stay as they were sent. */
  updateRequest(requestId: string, payload: CreateInterDepartmentRequest) {
    return this.send(`/${requestId}`, {
      title: payload.title.trim(), description: payload.description.trim(), priority: payload.priority, dueDate: payload.dueDate,
      formValues: this.normalizeFormValues(payload.formValues), note: payload.note.trim() || null
    }, 'Đã lưu thay đổi của phiếu.', 'put');
  }

  withdrawRequest(requestId: string) {
    return this.send(`/${requestId}/withdraw`, {}, 'Đã rút phiếu.');
  }

  acknowledgeRequest(requestId: string) {
    return this.send(`/${requestId}/acknowledge`, {}, 'Đã tiếp nhận phiếu.');
  }

  assignOwner(requestId: string, ownerId: string) {
    return this.send(`/${requestId}/assign-owner`, { ownerId }, 'Đã phân công người xử lý.');
  }

  updateStatus(requestId: string, status: RequestStatus) {
    return this.send(`/${requestId}/status`, { status }, `Đã chuyển phiếu sang "${this.getStatusLabel(status)}".`);
  }

  closeRequest(requestId: string) {
    return this.send(`/${requestId}/close`, {}, 'Đã xác nhận kết quả và đóng phiếu.');
  }

  addMessage(requestId: string, body: string) {
    return this.send(`/${requestId}/messages`, { body: body.trim() }, 'Đã gửi trao đổi.');
  }

  /** Reports success only after the server confirmed the change; nothing on screen changes before that. */
  private async send(path: string, body: object, done: string, method: 'post' | 'put' = 'post'): Promise<RequestActionResult> {
    if (this.saving()) return { success: false, message: 'Đang lưu thao tác trước. Vui lòng chờ.' };
    this.saving.set(true);
    try {
      const receipt = await firstValueFrom(this.http[method](`${API_BASE_URL}/inter-department-requests${path}`, body)) as { id?: string } | null;
      return { success: true, message: done, id: receipt?.id };
    } catch (error) {
      return { success: false, message: this.describe(error) };
    } finally {
      this.saving.set(false);
    }
  }

  private describe(error: unknown) {
    switch (error instanceof HttpErrorResponse ? error.status : 0) {
      case 400: return 'Chưa lưu: thông tin phiếu chưa hợp lệ. Hãy kiểm tra lại các ô đã nhập.';
      case 403: return 'Chưa lưu: bạn không có quyền thực hiện thao tác này.';
      case 404: return 'Chưa lưu: không tìm thấy phiếu, hoặc bạn không còn quyền xem.';
      case 409: return 'Chưa lưu: phiếu đã đổi trạng thái. Hãy tải lại rồi thử lại.';
      case 429: return 'Chưa lưu: bạn thao tác quá nhanh. Vui lòng chờ một phút.';
      default: return 'Chưa xác nhận được với máy chủ. Hãy kiểm tra kết nối và tải lại trước khi thử lại.';
    }
  }

  getOwnersByDepartment(departmentId: string) {
    return this.ownerOptions().filter((owner) => owner.departmentId === departmentId);
  }

  getStatusLabel(status: RequestStatus) {
    return REQUEST_STATUS_LABELS[status] ?? status;
  }

  getTypeLabel(type: RequestType) {
    return this.slaPolicies().find((policy) => policy.key === type)?.label ?? type;
  }

  readonly summaryFactory = (items: InterDepartmentRequest[]) => [
    { label: 'Tổng yêu cầu', value: items.length, helper: 'Phiếu đang hiển thị', icon: 'pi-inbox', tone: 'blue' },
    {
      label: 'Chờ tiếp nhận',
      value: items.filter((request) => request.status === 'new').length,
      helper: 'Bên nhận chưa xác nhận', icon: 'pi-clock', tone: 'amber'
    },
    {
      label: 'Đang mở',
      value: items.filter((request) => !['closed', 'rejected', 'cancelled'].includes(request.status)).length,
      helper: 'Chưa đóng, từ chối hoặc rút', icon: 'pi-sync', tone: 'violet'
    },
    {
      label: 'Quá hạn',
      value: items.filter((request) => request.sla.breached).length,
      helper: 'Vượt thời gian cam kết', icon: 'pi-exclamation-triangle',
      tone: items.some((request) => request.sla.breached) ? 'red' : 'green'
    }
  ];

  readonly statusBucketFactory = (items: InterDepartmentRequest[]) => [
    { label: 'Mới gửi', count: items.filter((request) => request.status === 'new').length, tone: 'blue' },
    {
      label: 'Đã tiếp nhận',
      count: items.filter((request) => request.status === 'received').length,
      tone: 'slate'
    },
    {
      label: 'Đang xử lý',
      count: items.filter((request) => ['processing', 'waiting-requester', 'waiting-target'].includes(request.status)).length,
      tone: 'amber'
    },
    {
      label: 'Hoàn tất / Đóng',
      count: items.filter((request) => ['done', 'closed'].includes(request.status)).length,
      tone: 'emerald'
    }
  ];

  readonly departmentSummaryFactory = (items: InterDepartmentRequest[]) =>
    this.departmentOptions()
      .map((department) => {
        const matching = items.filter((request) => request.targetDepartmentId === department.id);

        return {
          id: department.id,
          label: department.name,
          total: matching.length,
          open: matching.filter((request) => !['closed', 'rejected', 'cancelled'].includes(request.status)).length,
          breached: matching.filter((request) => request.sla.breached).length
        };
      })
      .filter((department) => department.total > 0)
      .sort((left, right) => right.total - left.total);

  private normalizeFormValues(values: Record<string, string>) {
    return Object.entries(values).reduce<Record<string, string>>((result, [key, value]) => {
      const normalizedKey = key.trim();
      const normalizedValue = value.trim();

      if (normalizedKey && normalizedValue) {
        result[normalizedKey] = normalizedValue;
      }

      return result;
    }, {});
  }
}
