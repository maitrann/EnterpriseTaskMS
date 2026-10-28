import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, EventEmitter, Input, Output, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { EntityId } from '../../../../core/models/common-id.model';
import { TaskCommentPage } from '../../../../core/models/task-comment.model';
import { TaskApiClient } from '../../../../core/services/task-api.client';

@Component({
  selector: 'app-task-comments', standalone: true, imports: [CommonModule, FormsModule],
  templateUrl: './task-comments.component.html', styleUrl: './task-comments.component.scss'
})
export class TaskCommentsComponent {
  private readonly api = inject(TaskApiClient);
  private id: EntityId | null = null;
  private loadVersion = 0;
  @Input({ required: true }) set taskId(value: EntityId) {
    if (value === this.id) return;
    this.id = value; this.page.set(null); this.draft.set(''); this.isInternal.set(false);
    this.posting.set(false); this.error.set(''); this.notice.set(''); void this.load(1);
  }
  @Output() saved = new EventEmitter<void>();
  readonly page = signal<TaskCommentPage | null>(null);
  readonly loading = signal(false);
  readonly posting = signal(false);
  readonly error = signal('');
  readonly notice = signal('');
  readonly draft = signal('');
  readonly isInternal = signal(false);
  async load(page = this.page()?.page ?? 1) {
    const id = this.id; if (id == null) return;
    const version = ++this.loadVersion; this.loading.set(true); this.error.set('');
    try {
      const result = await this.api.getComments(id, page);
      if (id !== this.id || version !== this.loadVersion) return;
      this.page.set(result); if (!result.canWriteInternal) this.isInternal.set(false);
    } catch {
      if (id === this.id && version === this.loadVersion) {
        this.page.set(null); this.error.set('Không tải được bình luận. Vui lòng thử lại.');
      }
    } finally { if (id === this.id && version === this.loadVersion) this.loading.set(false); }
  }
  setVisibility(value: boolean) { this.isInternal.set(value); }
  async send() {
    const id = this.id; const content = this.draft();
    if (id == null || this.posting() || !content.trim() || content.length > 10000) return;
    this.posting.set(true); this.error.set(''); this.notice.set('');
    try {
      await this.api.addComment(id, { content, isInternal: this.isInternal() });
      if (id !== this.id) return;
      this.draft.set(''); this.notice.set('Đã gửi bình luận.'); this.saved.emit(); await this.load(1);
    } catch (error) {
      if (id !== this.id) return;
      this.error.set(error instanceof HttpErrorResponse && error.status === 403
        ? 'Bạn không có quyền gửi bình luận với chế độ này.'
        : 'Chưa xác nhận được việc gửi bình luận. Nội dung đã được giữ lại.');
    } finally { if (id === this.id) this.posting.set(false); }
  }
}
