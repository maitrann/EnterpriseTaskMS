import { ServerListState } from '../../shared/ui/server-list-controls/server-list-state';
import { ServerListControlsComponent, ServerListPagerComponent } from '../../shared/ui/server-list-controls/server-list-controls.component';
import { DialogDirective } from '../../shared/ui/dialog/dialog.directive';
import { LoadingPanelComponent } from '../../shared/ui/loading-panel/loading-panel.component';
import { CommonModule } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';

import {
  CreateInterDepartmentRequest,
  InterDepartmentRequest,
  REQUEST_ENDED,
  REQUEST_NEXT_STATUSES,
  REQUEST_PRIORITY_LABELS,
  RequestPriority,
  RequestStatus,
  RequestType
} from '../../core/models/inter-department-request.model';
import { AttachmentService } from '../../core/services/attachment.service';
import { FilePickerComponent } from '../../shared/ui/file-picker/file-picker.component';
import { TaskAttachmentsComponent } from '../task/components/task-attachments/task-attachments.component';
import { ConfirmService } from '../../core/services/confirm.service';
import { AuthService } from '../../core/services/auth.service';
import { InterDepartmentRequestService, RequestActionResult } from '../../core/services/inter-department-request.service';
import {
  CustomSelectComponent,
  CustomSelectOption
} from '../../shared/ui/custom-select/custom-select.component';

type RequestFilters = {
  type: string;
  targetDepartmentId: string;
  status: string;
};

type RequestFieldTemplate = {
  key: string;
  label: string;
  placeholder: string;
};

const REQUEST_TYPE_TEMPLATES: Record<RequestType, RequestFieldTemplate[]> = {
  procurement: [
    { key: 'Hạng mục mua sắm', label: 'Hạng mục mua sắm', placeholder: 'Máy in, bàn ghế, vật tư...' },
    { key: 'Số lượng / ngân sách', label: 'Số lượng / ngân sách', placeholder: 'Nhập số lượng hoặc ngân sách' },
    { key: 'Lý do', label: 'Lý do', placeholder: 'Bối cảnh cần mua sắm' }
  ],
  asset: [
    { key: 'Loại thiết bị', label: 'Loại thiết bị', placeholder: 'Laptop, màn hình, thẻ ra vào...' },
    { key: 'Mục đích', label: 'Mục đích', placeholder: 'Onboarding, thay thế, cấp bổ sung...' },
    { key: 'Địa điểm giao', label: 'Địa điểm giao', placeholder: 'Tầng / khu vực bàn giao' }
  ],
  'it-support': [
    { key: 'Hệ thống / dịch vụ', label: 'Hệ thống / dịch vụ', placeholder: 'Email, VPN, phần mềm, wifi...' },
    { key: 'Mức độ ảnh hưởng', label: 'Mức độ ảnh hưởng', placeholder: '1 người dùng, 1 phòng ban...' },
    { key: 'Mô tả lỗi', label: 'Mô tả lỗi', placeholder: 'Mô tả ngắn gọn vấn đề gặp phải' }
  ],
  payment: [
    { key: 'Số tiền đề nghị', label: 'Số tiền đề nghị', placeholder: 'Nhập tổng giá trị' },
    { key: 'Hình thức', label: 'Hình thức', placeholder: 'Thanh toán, tạm ứng, hoàn ứng...' },
    { key: 'Mã tham chiếu', label: 'Mã tham chiếu', placeholder: 'Campaign, đề xuất, chứng từ...' }
  ],
  recruitment: [
    { key: 'Vị trí', label: 'Vị trí', placeholder: 'Tên vị trí cần tuyển' },
    { key: 'Số lượng', label: 'Số lượng', placeholder: 'Nhập số lượng cần tuyển' },
    { key: 'Thời điểm cần', label: 'Thời điểm cần', placeholder: 'Ngày nhân sự bắt đầu làm' }
  ],
  'communication-design': [
    { key: 'Định dạng', label: 'Định dạng', placeholder: 'Poster, social post, deck, video...' },
    { key: 'Key message', label: 'Key message', placeholder: 'Thông điệp chính cần truyền tải' },
    { key: 'Mốc phát hành', label: 'Mốc phát hành', placeholder: 'Ngày cần bàn giao sản phẩm' }
  ],
  legal: [
    { key: 'Loại hồ sơ', label: 'Loại hồ sơ', placeholder: 'Hợp đồng, phụ lục, văn bản...' },
    { key: 'Đối tác / đơn vị', label: 'Đối tác / đơn vị', placeholder: 'Nhập tên đối tác hoặc đơn vị' },
    { key: 'Mốc áp dụng', label: 'Mốc áp dụng', placeholder: 'Ngày cần có ý kiến pháp lý' }
  ]
};

@Component({
  standalone: true,
  selector: 'app-inter-department-request',
  imports: [CommonModule, FormsModule, CustomSelectComponent, ServerListControlsComponent, ServerListPagerComponent, LoadingPanelComponent, DialogDirective, FilePickerComponent, TaskAttachmentsComponent],
  templateUrl: './inter-department-request.component.html',
  styleUrl: './inter-department-request.component.scss'
})
export class InterDepartmentRequestComponent {
  private readonly requestService = inject(InterDepartmentRequestService);
  private readonly authService = inject(AuthService);
  private readonly confirm = inject(ConfirmService);

  readonly list = new ServerListState<InterDepartmentRequest>('inter-department-requests');
  readonly currentUser = this.authService.user;
  private readonly attachments = inject(AttachmentService);
  private readonly uploading = signal(false);
  readonly files = signal<File[]>([]);
  readonly fileNames = computed(() => this.files().map((file) => file.name));
  readonly saving = computed(() => this.requestService.saving() || this.uploading());
  /** The session only carries the department id; the name comes from the same list as the form. */
  readonly currentDepartmentName = computed(() => {
    const id = this.currentUser()?.departmentId;
    return this.departments().find((department) => String(department.id) === String(id))?.name ?? 'Chưa gán phòng ban';
  });
  readonly departments = this.requestService.departmentOptions;
  readonly optionsError = this.requestService.optionsError;
  reloadOptions() { return this.requestService.loadOptions(); }
  readonly statusOptions = this.requestService.statusOptions;
  readonly requestTypeOptions = this.requestService.requestTypeOptions;

  readonly departmentSelectOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Tất cả' },
    ...this.departments().map((department) => ({
      value: department.id,
      label: department.name
    }))
  ]);

  readonly requestTypeSelectOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Tất cả' },
    ...this.requestTypeOptions()
  ]);

  readonly filterStatusOptions = computed<CustomSelectOption[]>(() => [
    { value: '', label: 'Tất cả' },
    ...this.statusOptions
  ]);

  readonly workflowStatusOptions = computed<CustomSelectOption[]>(() => {
    const request = this.editingRequest();
    return (request ? REQUEST_NEXT_STATUSES[request.status] : [])
      .map((value) => ({ value, label: this.getStatusLabel(value), groupLabel: 'Trạng thái' }));
  });

  readonly priorityOptions: CustomSelectOption<RequestPriority>[] =
    (Object.keys(REQUEST_PRIORITY_LABELS) as RequestPriority[]).map((value) => ({ value, label: REQUEST_PRIORITY_LABELS[value] }));

  readonly filters = computed<RequestFilters>(() => ({ type: this.list.query()['type'] || '', targetDepartmentId: this.list.query()['departmentId'] || '', status: this.list.query()['status'] || '' }));

  readonly feedbackMessage = signal('');
  /** Shown next to the action that failed, inside the open dialog if there is one. */
  readonly actionError = signal('');
  readonly selectedRequest = signal<InterDepartmentRequest | null>(null);
  readonly editingRequest = signal<InterDepartmentRequest | null>(null);
  readonly assigningRequest = signal<InterDepartmentRequest | null>(null);
  readonly editingStatus = signal<RequestStatus>('processing');
  readonly messageDraft = signal('');
  readonly selectedOwnerId = signal('');

  readonly isCreateModalOpen = signal(false);
  /** The request the form changes; null while it creates one. */
  readonly correcting = signal<InterDepartmentRequest | null>(null);
  readonly createForm = signal<CreateInterDepartmentRequest>(this.getInitialForm());

  readonly availableRequests = this.list.items;
  readonly filteredRequests = this.list.items;

  readonly summaryCards = computed(() => this.requestService.summaryFactory(this.filteredRequests()));
  readonly statusBuckets = computed(() => this.requestService.statusBucketFactory(this.filteredRequests()));
  readonly templateFields = computed(() => REQUEST_TYPE_TEMPLATES[this.createForm().type] ?? []);

  readonly ownerSelectOptions = computed<CustomSelectOption[]>(() => {
    const departmentId =
      this.assigningRequest()?.targetDepartmentId ?? this.createForm().targetDepartmentId;

    return this.requestService.getOwnersByDepartment(departmentId).map((owner) => ({
      value: owner.id,
      label: owner.name,
      description: owner.departmentName
    }));
  });

  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  constructor() {
    // A notification links to ?requestId=...; the server checks access again.
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      const id = params.get('requestId');
      if (id && id !== this.selectedRequest()?.id) void this.openLinked(id);
    });
  }

  private async openLinked(id: string) {
    try {
      const request = await this.requestService.getRequest(id);
      if (this.route.snapshot.queryParamMap.get('requestId') === id) this.openDetail(request);
    } catch { this.actionError.set('Không mở được phiếu này: phiếu không còn, hoặc bạn không có quyền xem.'); }
  }

  openCreateModal() {
    this.correcting.set(null);
    this.createForm.set(this.getInitialForm());
    this.files.set([]);
    this.clearMessages();
    this.isCreateModalOpen.set(true);
  }

  openCorrection(request: InterDepartmentRequest) {
    this.clearMessages();
    this.correcting.set(request);
    this.createForm.set({
      type: request.type, title: request.title, description: request.description, targetDepartmentId: String(request.targetDepartmentId), priority: request.priority,
      dueDate: request.dueDate.split('/').reverse().join('-'), formValues: { ...this.buildTemplateValues(request.type), ...request.formValues }, note: request.note ?? ''
    });
    this.isCreateModalOpen.set(true);
  }

  async withdraw(request: InterDepartmentRequest) {
    if (!(await this.confirm.ask({ title: 'Rút phiếu này?', message: `${request.targetDepartment} sẽ không xử lý "${request.title}" nữa. Phiếu vẫn nằm trong danh sách với trạng thái Đã rút.`, confirm: 'Rút phiếu' }))) return;
    await this.run(this.requestService.withdrawRequest(request.id));
  }

  private isOwn(request: InterDepartmentRequest) { return request.requesterUserId === this.currentUser()?.id; }
  canCorrect(request: InterDepartmentRequest) { return this.isOwn(request) && request.status === 'new'; }
  canWithdraw(request: InterDepartmentRequest) { return this.isOwn(request) && (request.status === 'new' || request.status === 'received'); }

  closeCreateModal() {
    if (this.saving()) return;
    this.actionError.set('');
    this.isCreateModalOpen.set(false);
  }

  updateTextField<K extends keyof CreateInterDepartmentRequest>(field: K, value: CreateInterDepartmentRequest[K]) {
    this.createForm.update((form) => ({
      ...form,
      [field]: value
    }));
  }

  updateRequestType(type: RequestType) {
    this.createForm.update((form) => ({
      ...form,
      type,
      formValues: this.buildTemplateValues(type)
    }));
  }

  updateTargetDepartment(departmentId: string) {
    const department = this.departments().find((item) => String(item.id) === departmentId);

    this.createForm.update((form) => ({
      ...form,
      targetDepartmentId: department ? String(department.id) : ''
    }));
  }

  updateTemplateValue(key: string, value: string) {
    this.createForm.update((form) => ({
      ...form,
      formValues: {
        ...form.formValues,
        [key]: value
      }
    }));
  }

  updateFilter<K extends keyof RequestFilters>(field: K, value: RequestFilters[K]) {
    this.list.change({ [field === 'targetDepartmentId' ? 'departmentId' : field]: value || null });
  }

  clearFilters() {
    this.list.change({ type: null, departmentId: null, status: null, search: null });
  }

  async createRequest() {
    const form = this.createForm();
    const missing = [
      form.targetDepartmentId ? '' : 'bên nhận', form.dueDate ? '' : 'hạn xử lý',
      form.title.trim() ? '' : 'tiêu đề', form.description.trim() ? '' : 'mô tả'
    ].filter(Boolean);
    if (missing.length) {
      this.actionError.set(`Cần nhập ${missing.join(', ')} trước khi lưu phiếu.`);
      return;
    }

    const target = this.correcting();
    if (this.saving()) return;
    let failed: string[] = [];
    const save = target ? this.requestService.updateRequest(target.id, form) : this.requestService.createRequest(form).then(async (result) => {
      if (result.success && this.files().length) failed = await this.sendFiles(result.id);
      return result;
    });
    if (!(await this.run(save))) return;
    this.isCreateModalOpen.set(false);
    // The request itself is saved, so this is not a reason to send it again.
    if (failed.length) this.actionError.set(`Đã tạo phiếu, nhưng chưa tải lên được ${failed.join(', ')}. Hãy mở phiếu và thêm lại tệp.`);
  }

  private async sendFiles(id?: string) {
    if (!id) return this.fileNames();
    this.uploading.set(true);
    try { return await this.attachments.uploadAll(id, this.files(), 'inter-department-requests'); }
    finally { this.uploading.set(false); }
  }

  openDetail(request: InterDepartmentRequest) {
    this.clearMessages();
    this.selectedRequest.set(request);
    this.messageDraft.set('');
  }

  closeDetail() {
    this.actionError.set('');
    this.selectedRequest.set(null);
    this.messageDraft.set('');
    if (this.route.snapshot.queryParamMap.has('requestId')) void this.router.navigate([], { relativeTo: this.route, queryParams: { requestId: null }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  openStatusModal(request: InterDepartmentRequest) {
    this.clearMessages();
    this.editingRequest.set(request);
    this.editingStatus.set(REQUEST_NEXT_STATUSES[request.status][0]);
  }

  closeStatusModal() {
    if (this.saving()) return;
    this.actionError.set('');
    this.editingRequest.set(null);
  }

  openAssignModal(request: InterDepartmentRequest) {
    this.clearMessages();
    this.assigningRequest.set(request);
    this.selectedOwnerId.set('');
  }

  closeAssignModal() {
    if (this.saving()) return;
    this.actionError.set('');
    this.assigningRequest.set(null);
    this.selectedOwnerId.set('');
  }

  acknowledgeRequest(request: InterDepartmentRequest) {
    return this.run(this.requestService.acknowledgeRequest(request.id));
  }

  async assignOwner() {
    const request = this.assigningRequest();
    if (!request) return;
    if (!this.selectedOwnerId()) {
      this.actionError.set('Cần chọn người xử lý trước khi lưu phân công.');
      return;
    }

    if (await this.run(this.requestService.assignOwner(request.id, this.selectedOwnerId()))) this.assigningRequest.set(null);
  }

  async saveStatusUpdate() {
    const request = this.editingRequest();
    if (!request) return;
    if (await this.run(this.requestService.updateStatus(request.id, this.editingStatus()))) this.editingRequest.set(null);
  }

  async addMessageToSelectedRequest() {
    const request = this.selectedRequest();
    const draft = this.messageDraft().trim();
    if (!request || !draft) return;
    // The draft is kept when saving fails, so nothing has to be typed again.
    if (await this.run(this.requestService.addMessage(request.id, draft))) this.messageDraft.set('');
  }

  async closeSelectedRequest() {
    const request = this.selectedRequest();
    if (request) await this.run(this.requestService.closeRequest(request.id));
  }

  canAcknowledge(request: InterDepartmentRequest) {
    return request.canCoordinate && request.status === 'new';
  }

  canAssign(request: InterDepartmentRequest) {
    return request.canCoordinate && request.status === 'received';
  }

  canUpdateStatus(request: InterDepartmentRequest) {
    return request.canCoordinate && !!request.ownerId && REQUEST_NEXT_STATUSES[request.status].length > 0;
  }

  canClose(request: InterDepartmentRequest) {
    return (request.canCoordinate || request.requesterUserId === this.currentUser()?.id) && request.status === 'done';
  }

  getPriorityLabel(priority: RequestPriority) {
    return REQUEST_PRIORITY_LABELS[priority] ?? priority;
  }

  getStatusLabel(status: RequestStatus) {
    return this.requestService.getStatusLabel(status);
  }

  getTypeLabel(type: RequestType) {
    return this.requestService.getTypeLabel(type);
  }

  isDueSoon(request: InterDepartmentRequest) {
    return !request.sla.breached && !REQUEST_ENDED.includes(request.status) && request.sla.remainingHours <= request.sla.warnHours;
  }

  getSlaChipLabel(request: InterDepartmentRequest) {
    if (request.status === 'cancelled') return 'Đã rút';
    if (REQUEST_ENDED.includes(request.status)) {
      return request.sla.breached ? `Trễ ${Math.abs(request.sla.remainingHours)}h` : 'Đúng hạn';
    }

    if (request.sla.breached) {
      return `Quá ${Math.abs(request.sla.remainingHours)}h`;
    }

    return `Còn ${request.sla.remainingHours}h`;
  }

  getTemplateEntries(request: InterDepartmentRequest) {
    return Object.entries(request.formValues);
  }

  trackByKey(index: number, entry: [string, string]) {
    return `${index}-${entry[0]}`;
  }

  private clearMessages() {
    this.feedbackMessage.set('');
    this.actionError.set('');
  }

  private async run(action: Promise<RequestActionResult>) {
    this.clearMessages();
    const result = await action;
    if (!result.success) {
      this.actionError.set(result.message);
      return false;
    }

    await this.list.reload();
    // Show the confirmed version in the open dialog, also when the current page or filter does not include the request.
    const open = this.selectedRequest();
    if (open && !this.list.error()) {
      const fresh = this.list.items().find((item) => item.id === open.id) ?? await this.requestService.getRequest(open.id).catch(() => null);
      this.selectedRequest.set(fresh);
    }
    this.feedbackMessage.set(result.message);
    return true;
  }

  private getInitialForm(): CreateInterDepartmentRequest {
    const type: RequestType = 'it-support';
    const due = new Date();
    due.setDate(due.getDate() + 3);

    return {
      type,
      title: '',
      description: '',
      targetDepartmentId: '',
      priority: 'medium',
      dueDate: `${due.getFullYear()}-${String(due.getMonth() + 1).padStart(2, '0')}-${String(due.getDate()).padStart(2, '0')}`,
      formValues: this.buildTemplateValues(type),
      note: ''
    };
  }

  private buildTemplateValues(type: RequestType) {
    return REQUEST_TYPE_TEMPLATES[type].reduce<Record<string, string>>((result, field) => {
      result[field.key] = '';
      return result;
    }, {});
  }
}
