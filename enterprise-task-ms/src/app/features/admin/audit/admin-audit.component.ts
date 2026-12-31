import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { TableLazyLoadEvent, TableModule } from 'primeng/table';

import { AuditLogEntry } from '../../../core/models/audit.model';
import { AuditService, actionLabel, changeLines, entityLabel } from '../../../core/services/audit.service';

/** P2-03: system audit log. Admin sees everything, managers see their own and scoped departments. */
@Component({
  standalone: true,
  selector: 'app-admin-audit',
  imports: [CommonModule, FormsModule, ButtonModule, TableModule],
  templateUrl: './admin-audit.component.html',
  styleUrl: './admin-audit.component.scss'
})
export class AdminAuditComponent {
  private readonly audit = inject(AuditService);

  readonly rows = signal<AuditLogEntry[]>([]);
  readonly totalItems = signal(0);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly page = signal(1);
  readonly pageSize = signal(20);
  readonly rowsPerPageOptions = [20, 50, 100];

  readonly entityOptions = [
    { label: 'Tất cả', value: '' },
    { label: 'Công việc', value: 'task' },
    { label: 'Nhiệm vụ con', value: 'subtask' },
    { label: 'Bình luận', value: 'task_comment' },
    { label: 'Tệp đính kèm', value: 'attachment' },
    { label: 'Người dùng', value: 'user' },
    { label: 'Phòng ban', value: 'department' },
    { label: 'Phiếu liên phòng ban', value: 'inter_request' }
  ];

  // Filters (bound to the form). Dates are yyyy-MM-dd from <input type="date">.
  action = '';
  entityName = '';
  entityId = '';
  actorId = '';
  fromDate = '';
  toDate = '';

  readonly actionLabel = actionLabel;
  readonly changeLines = changeLines;
  readonly entityLabel = entityLabel;

  async search(): Promise<void> {
    this.page.set(1);
    await this.load();
  }

  async reset(): Promise<void> {
    this.action = this.entityName = this.entityId = this.actorId = this.fromDate = this.toDate = '';
    await this.search();
  }

  async onLazyLoad(event: TableLazyLoadEvent): Promise<void> {
    const rows = event.rows ?? this.pageSize();
    this.pageSize.set(rows);
    this.page.set(Math.floor((event.first ?? 0) / rows) + 1);
    await this.load();
  }

  async load(): Promise<void> {
    if (this.fromDate && this.toDate && this.fromDate > this.toDate) {
      this.error.set('Ngày bắt đầu phải trước ngày kết thúc.');
      return;
    }
    this.loading.set(true);
    this.error.set('');
    try {
      const result = await this.audit.auditLogs({
        action: this.action, entityName: this.entityName, entityId: this.entityId, actorId: this.actorId,
        from: this.fromDate ? vietnamInstant(this.fromDate, '00:00:00.000') : undefined,
        to: this.toDate ? vietnamInstant(this.toDate, '23:59:59.999') : undefined,
        page: this.page(), pageSize: this.pageSize()
      });
      this.rows.set(result.items);
      this.totalItems.set(result.totalItems);
    } catch (error) {
      this.rows.set([]);
      this.totalItems.set(0);
      this.error.set(messageFor(error));
    } finally {
      this.loading.set(false);
    }
  }
}

/** The log is read by the Vietnamese calendar (UTC+7), like every deadline. */
function vietnamInstant(day: string, time: string): string {
  return new Date(`${day}T${time}+07:00`).toISOString();
}

export function messageFor(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 403) return 'Bạn không có quyền xem nhật ký hệ thống.';
    if (error.status === 400) return 'Bộ lọc không hợp lệ (khoảng thời gian tối đa 92 ngày, tối đa 100 dòng mỗi trang).';
  }
  return 'Không tải được nhật ký. Vui lòng thử lại.';
}
