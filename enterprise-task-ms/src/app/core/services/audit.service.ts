import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../constants/app.constants';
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
  'task.assignment_added': 'thêm người tham gia',
  'task.assignment_removed': 'bỏ người tham gia',
  'task.extension_requested': 'xin gia hạn',
  'task.extension_reviewed': 'duyệt yêu cầu gia hạn',
  'task.comment_created': 'thêm bình luận',
  'task.comment_mentioned': 'nhắc tên trong bình luận',
  'task.attachment_added': 'thêm tệp đính kèm',
  'task.attachment_deleted': 'xóa tệp đính kèm',
  'subtask.insert': 'thêm nhiệm vụ con',
  'subtask.update': 'cập nhật nhiệm vụ con',
  'subtask.delete': 'xóa nhiệm vụ con',
  'user.locked': 'khóa tài khoản',
  'user.unlocked': 'mở khóa tài khoản',
  'user.role_assigned': 'cấp vai trò',
  'user.role_removed': 'gỡ vai trò',
  'user.scope_assigned': 'cấp phạm vi phòng ban',
  'user.scope_removed': 'gỡ phạm vi phòng ban',
  'department.created': 'tạo phòng ban',
  'department.updated': 'cập nhật phòng ban',
  'department.manager_assigned': 'đổi trưởng phòng',
  'department.deactivated': 'ngừng hoạt động phòng ban',
  'inter_request.created': 'tạo phiếu liên phòng ban',
  'inter_request.status_changed': 'đổi trạng thái phiếu',
  'inter_request.owner_assigned': 'phân công người xử lý phiếu',
  'inter_request.message_added': 'gửi trao đổi trên phiếu',
  'inter_request.closed': 'đóng phiếu',
  'inter_request.updated': 'cập nhật phiếu'
};

export function actionLabel(action: string): string {
  return ACTION_LABELS[action] ?? action;
}

const FIELD_LABELS: Record<string, string> = {
  title: 'Tiêu đề', descriptionLength: 'Mô tả (số ký tự)', department_id: 'Phòng ban', project_id: 'Dự án',
  security_level: 'Mức bảo mật', is_confidential: 'Bảo mật', estimated_hours: 'Giờ ước tính', start_date: 'Ngày bắt đầu',
  status_id: 'Trạng thái', priority_id: 'Ưu tiên', due_date: 'Hạn chót', progress: 'Tiến độ', status: 'Trạng thái',
  ownerId: 'Người xử lý', assignmentType: 'Vai trò', roleCode: 'Vai trò', isActive: 'Đang hoạt động', reviewStatus: 'Kết quả duyệt'
};

/** Short "field: old → new" lines for display. Values are already redacted server-side. */
export function changeLines(entry: TaskTimelineEntry): string[] {
  const before = entry.oldValue ?? {};
  const after = entry.newValue ?? {};
  const keys = Object.keys(after).filter((key) => key in FIELD_LABELS);
  return keys.map((key) => {
    const label = FIELD_LABELS[key];
    const from = format(before[key]);
    const to = format(after[key]);
    return key in before ? `${label}: ${from} → ${to}` : `${label}: ${to}`;
  });
}

function format(value: unknown): string {
  if (value === null || value === undefined || value === '') return '—';
  if (typeof value === 'boolean') return value ? 'có' : 'không';
  return String(value);
}
