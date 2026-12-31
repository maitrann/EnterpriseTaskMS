import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../constants/app.constants';
import { getTaskStatusLabel } from '../constants/task-status.constants';
import { REQUEST_PRIORITY_LABELS, REQUEST_STATUS_LABELS } from '../models/inter-department-request.model';
import { PROJECT_STATUS_LABELS } from '../models/project.model';
import { AuditLogEntry, AuditLogFilter, AuditPage, TaskTimelineEntry, TimelineGroup } from '../models/audit.model';

@Injectable({ providedIn: 'root' })
export class AuditService {
  private readonly http = inject(HttpClient);

  taskTimeline(taskId: string, page = 1, pageSize = 20): Promise<AuditPage<TaskTimelineEntry>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return firstValueFrom(this.http.get<AuditPage<TaskTimelineEntry>>(
      `${API_BASE_URL}/tasks/${encodeURIComponent(taskId)}/timeline`, { params }));
  }

  auditLogs(filter: AuditLogFilter): Promise<AuditPage<AuditLogEntry>> {
    return firstValueFrom(this.http.get<AuditPage<AuditLogEntry>>(`${API_BASE_URL}/audit-logs`, { params: toParams(filter) }));
  }
}

export function toParams(filter: AuditLogFilter): HttpParams {
  let params = new HttpParams().set('page', filter.page).set('pageSize', filter.pageSize);
  for (const key of ['action', 'entityName', 'entityId', 'actorId', 'from', 'to'] as const) {
    const value = filter[key]?.trim();
    if (value) params = params.set(key, value);
  }
  return params;
}

/** Groups consecutive entries that share a correlation id (one API request) into one timeline item. */
export function groupTimeline(entries: TaskTimelineEntry[]): TimelineGroup[] {
  const groups: TimelineGroup[] = [];
  for (const entry of entries) {
    const last = groups.at(-1);
    if (last && entry.correlationId && last.key === entry.correlationId) {
      last.entries.push(entry);
      continue;
    }
    groups.push({ key: entry.correlationId ?? entry.id, createdAt: entry.createdAt, actorName: entry.actorName, entries: [entry] });
  }
  return groups;
}

const ACTION_LABELS: Record<string, string> = {
  'task.created': 'tạo công việc',
  'task.updated': 'cập nhật thông tin công việc',
  'task.status_changed': 'đổi trạng thái',
  'task.priority_changed': 'đổi mức ưu tiên',
  'task.due_date_changed': 'đổi hạn chót',
  'task.progress_changed': 'cập nhật tiến độ',
  'task.archived': 'lưu trữ công việc',
  'task.restored': 'khôi phục công việc',
  'task.dependency_added': 'thêm việc phải chờ',
  'task.dependency_removed': 'bỏ việc phải chờ',
  'task.assignment_added': 'thêm người tham gia',
  'task.assignment_removed': 'bỏ người tham gia',
  'task.extension_requested': 'xin gia hạn',
  'task.extension_reviewed': 'duyệt yêu cầu gia hạn',
  'task.comment_created': 'thêm bình luận',
  'task.comment_edited': 'sửa bình luận',
  'task.comment_deleted': 'xóa bình luận',
  'task.comment_mentioned': 'nhắc tên trong bình luận',
  'task.attachment_added': 'thêm tệp đính kèm',
  'task.attachment_deleted': 'xóa tệp đính kèm',
  'subtask.insert': 'thêm nhiệm vụ con',
  'subtask.update': 'cập nhật nhiệm vụ con',
  'subtask.delete': 'xóa nhiệm vụ con',
  'user.created': 'tạo tài khoản',
  'user.updated': 'sửa thông tin người dùng',
  'user.password_changed': 'tự đổi mật khẩu',
  'user.password_reset': 'đặt lại mật khẩu',
  'user.locked': 'khóa tài khoản',
  'user.unlocked': 'mở khóa tài khoản',
  'user.role_assigned': 'cấp vai trò',
  'user.role_removed': 'gỡ vai trò',
  'user.scope_assigned': 'cấp phạm vi phòng ban',
  'user.scope_removed': 'gỡ phạm vi phòng ban',
  'department.created': 'tạo phòng ban',
  'department.updated': 'cập nhật phòng ban',
  'department.manager_assigned': 'đổi trưởng phòng',
  'department.column_limit_changed': 'đổi giới hạn số việc của cột',
  'department.deactivated': 'ngừng hoạt động phòng ban',
  'task_template.created': 'tạo mẫu công việc',
  'task_template.updated': 'sửa mẫu công việc',
  'task_template.deleted': 'xóa mẫu công việc',
  'project.created': 'tạo dự án',
  'project.updated': 'sửa dự án',
  'inter_request.created': 'tạo phiếu liên phòng ban',
  'inter_request.status_changed': 'đổi trạng thái phiếu',
  'inter_request.owner_assigned': 'phân công người xử lý phiếu',
  'inter_request.message_added': 'gửi trao đổi trên phiếu',
  'inter_request.attachment_added': 'thêm tệp vào phiếu',
  'inter_request.attachment_deleted': 'xóa tệp của phiếu',
  'inter_request.closed': 'đóng phiếu',
  'inter_request.updated': 'cập nhật phiếu'
};

export function actionLabel(action: string): string {
  return ACTION_LABELS[action] ?? action;
}

const ENTITY_LABELS: Record<string, string> = {
  task: 'Công việc', subtask: 'Nhiệm vụ con', task_comment: 'Bình luận', attachment: 'Tệp đính kèm',
  task_extension_request: 'Yêu cầu gia hạn', task_dependency: 'Thứ tự công việc', user: 'Người dùng', department: 'Phòng ban', project: 'Dự án', task_template: 'Mẫu công việc', inter_request: 'Phiếu liên phòng ban'
};

export function entityLabel(entityName: string): string {
  return ENTITY_LABELS[entityName] ?? entityName;
}

const FIELD_LABELS: Record<string, string> = {
  fullName: 'Họ tên', email: 'Email', employeeCode: 'Mã nhân viên', jobTitle: 'Chức danh', departmentId: 'Phòng ban',
  code: 'Mã', title: 'Tiêu đề', descriptionLength: 'Mô tả (số ký tự)', department_id: 'Phòng ban', project_id: 'Dự án',
  security_level: 'Mức bảo mật', is_confidential: 'Bảo mật', estimated_hours: 'Giờ ước tính', start_date: 'Ngày bắt đầu', end_date: 'Ngày kết thúc', projectOwnerId: 'Người chủ trì', memberCount: 'Số thành viên',
  status_id: 'Trạng thái', priority_id: 'Ưu tiên', priority: 'Ưu tiên', due_date: 'Hạn chót', dueDate: 'Hạn chót',
  requestedDueDate: 'Hạn đề nghị', progress: 'Tiến độ', status: 'Trạng thái', maxTasks: 'Số việc tối đa', name: 'Tên', repeat: 'Lặp lại', day: 'Ngày lặp', ownerId: 'Người xử lý',
  assignmentType: 'Vai trò', roleCode: 'Vai trò', isActive: 'Đang hoạt động', reviewStatus: 'Kết quả duyệt'
};

// These hold ids that mean nothing to a reader; the log only says that they changed.
const REFERENCE_FIELDS = new Set(['department_id', 'departmentId', 'project_id', 'ownerId', 'projectOwnerId']);

const PRIORITY_BY_ID: Record<string, string> = { 1: 'Thấp', 2: 'Trung bình', 3: 'Cao', 4: 'Khẩn cấp' };
const SUBTASK_STATUS: Record<string, string> = { todo: 'Chưa làm', in_progress: 'Đang làm', done: 'Đã xong', cancelled: 'Đã hủy' };
const VALUE_LABELS: Record<string, Record<string, string>> = {
  priority_id: PRIORITY_BY_ID,
  priority: { ...PRIORITY_BY_ID, ...REQUEST_PRIORITY_LABELS },
  security_level: { internal: 'Nội bộ', confidential: 'Bảo mật', restricted: 'Hạn chế' },
  assignmentType: { assignee: 'Người xử lý chính', co_assignee: 'Người phối hợp', watcher: 'Người theo dõi' },
  roleCode: { admin: 'Quản trị viên', director: 'Giám đốc', manager: 'Trưởng phòng', employee: 'Nhân viên', watcher: 'Người theo dõi' },
  reviewStatus: { pending: 'Chờ duyệt', approved: 'Đồng ý', rejected: 'Từ chối' }
};

/** Short "field: old → new" lines for display. Values are already redacted server-side. */
export function changeLines(entry: TaskTimelineEntry): string[] {
  const before = entry.oldValue ?? {};
  const after = entry.newValue ?? {};
  return Object.keys(after).filter((key) => key in FIELD_LABELS).flatMap((key) => {
    const label = FIELD_LABELS[key];
    if (key in before) {
      // Checklist entries carry the whole row, so skip what stayed the same.
      if (JSON.stringify(before[key]) === JSON.stringify(after[key])) return [];
      if (REFERENCE_FIELDS.has(key)) return [`${label}: đã thay đổi`];
      return [`${label}: ${format(key, before[key], entry.entityName)} → ${format(key, after[key], entry.entityName)}`];
    }
    if (REFERENCE_FIELDS.has(key) || after[key] === null || after[key] === '') return [];
    return [`${label}: ${format(key, after[key], entry.entityName)}`];
  });
}

function format(key: string, value: unknown, entityName: string): string {
  if (value === null || value === undefined || value === '') return '—';
  if (typeof value === 'boolean') return value ? 'có' : 'không';
  const text = String(value);
  if (key === 'status_id') return getTaskStatusLabel(Number(text));
  if (key === 'status') return (entityName === 'subtask' ? SUBTASK_STATUS : entityName === 'project' ? PROJECT_STATUS_LABELS : REQUEST_STATUS_LABELS as Record<string, string>)[text] ?? text;
  if (key === 'progress') return `${text}%`;
  const date = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text);
  if (date) return `${date[3]}/${date[2]}/${date[1]}`;
  return VALUE_LABELS[key]?.[text] ?? text;
}