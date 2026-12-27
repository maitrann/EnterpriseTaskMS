import { CommonModule } from '@angular/common';
import { Component, computed, Input, signal } from '@angular/core';

import { TaskMemberOption } from '../../../../core/models/task-form.model';
import { TaskActivity } from '../../../../core/models/task-activity.model';

@Component({
  selector: 'app-task-activity-timeline',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './task-activity-timeline.component.html',
  styleUrl: './task-activity-timeline.component.scss'
})
export class TaskActivityTimelineComponent {
  @Input() set activities(value: TaskActivity[]) {
    this._activities.set(value ?? []);
  }

  @Input() people: TaskMemberOption[] = [];

  private readonly _activities = signal<TaskActivity[]>([]);

  readonly activitiesSorted = computed(() =>
    [...this._activities()].sort(
      (first, second) =>
        new Date(second.createdAt).getTime() - new Date(first.createdAt).getTime()
    )
  );

  actorName(activity: TaskActivity) {
    if (!activity.userId) return 'Hệ thống';
    return this.people.find((person) => person.id === activity.userId)?.label ?? 'Người khác';
  }

  getActionText(activity: TaskActivity) {
    switch (activity.actionType) {
      case 'subtask_insert': return 'thêm nhiệm vụ con';
      case 'subtask_update': return 'cập nhật nhiệm vụ con';
      case 'subtask_delete': return 'xóa nhiệm vụ con';
      case 'progress_mode_change': return 'đổi chế độ đồng bộ tiến độ';
      case 'completion_suggestion_change': return 'cập nhật gợi ý phê duyệt';
      case 'status_change':
        return 'cập nhật trạng thái';
      case 'priority_change':
        return 'đổi mức ưu tiên';
      case 'assignee_change':
        return 'đổi người phụ trách';
      case 'progress_change':
        return 'cập nhật tiến độ';
      case 'comment_created':
      case 'comment_added':
        return 'thêm ghi chú';
      case 'attachment_added':
        return 'thêm tệp đính kèm';
      case 'attachment_deleted':
        return 'xóa tệp đính kèm';
      case 'attachment_change':
        return 'cập nhật tệp đính kèm';
      case 'deadline_change':
        return 'đổi hạn xử lý';
      case 'processing_note_change':
        return 'cập nhật ghi chú xử lý';
      case 'accept_task':
        return 'nhận việc';
      case 'reject_acceptance':
        return 'từ chối tiếp nhận';
      case 'request_extension':
        return 'xin gia hạn';
      case 'approve_extension':
        return 'duyệt gia hạn';
      case 'reject_extension':
        return 'từ chối gia hạn';
      case 'transfer_assignee':
        return 'chuyển người xử lý';
      case 'complete_task':
        return 'hoàn thành công việc';
      case 'confirm_completion':
        return 'xác nhận hoàn thành';
      case 'cancel_task':
        return 'hủy công việc';
      case 'duplicate_task':
        return 'sao chép công việc';
      case 'create_similar_task':
        return 'tạo công việc tương tự';
      default:
        return activity.actionType ?? 'cập nhật công việc';
    }
  }

  formatTime(date: Date) {
    const diff = Date.now() - new Date(date).getTime();
    const minutes = Math.floor(diff / 60000);
    const hours = Math.floor(diff / 3600000);
    const days = Math.floor(diff / 86400000);

    if (minutes < 1) {
      return 'vừa xong';
    }

    if (minutes < 60) {
      return `${minutes} phút trước`;
    }

    if (hours < 24) {
      return `${hours} giờ trước`;
    }

    return `${days} ngày trước`;
  }

  displayValue(activity: TaskActivity, value?: string) {
    if(value == null) return '';
    if(activity.actionType==='progress_mode_change') return value==='true'?'Tự động':'Thủ công';
    if(activity.actionType==='completion_suggestion_change') return value==='true'?'Có gợi ý':'Chưa có gợi ý';
    return value;
  }
}
