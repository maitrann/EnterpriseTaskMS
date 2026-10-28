import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, EventEmitter, Input, Output, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { EntityId } from '../../../../core/models/common-id.model';
import { TaskComment, TaskCommentPage, TaskCommentUser } from '../../../../core/models/task-comment.model';
import { TaskApiClient } from '../../../../core/services/task-api.client';

@Component({
  selector: 'app-task-comments', standalone: true, imports: [CommonModule, FormsModule],
  templateUrl: './task-comments.component.html', styleUrl: './task-comments.component.scss'
})
export class TaskCommentsComponent {
  private readonly api = inject(TaskApiClient);
  private id: EntityId | null = null;
  private loadVersion = 0;
  private candidateVersion = 0;
  @Input({ required: true }) set taskId(value: EntityId) {
    if (value === this.id) return;
    this.id = value; this.page.set(null); this.draft.set(''); this.replyTo.set(null);
    this.isInternal.set(false); this.selected.set([]); this.candidates.set([]); this.search.set('');
    this.posting.set(false); this.error.set(''); this.notice.set('');
    this.candidateVersion++; this.candidatePage.set(1); this.candidateTotal.set(0);
    this.candidateLoading.set(false); this.candidateError.set('');
    void this.load(1);
  }
  @Output() saved = new EventEmitter<void>();
  readonly page = signal<TaskCommentPage | null>(null);
  readonly loading = signal(false);
  readonly posting = signal(false);
  readonly error = signal('');
  readonly notice = signal('');
  readonly draft = signal('');
  readonly isInternal = signal(false);
  readonly replyTo = signal<TaskComment | null>(null);
  readonly selected = signal<TaskCommentUser[]>([]);
  readonly candidates = signal<TaskCommentUser[]>([]);
  readonly candidatePage = signal(1);
  readonly candidateTotal = signal(0);
  readonly candidateLoading = signal(false);
  readonly candidateError = signal('');
  readonly search = signal('');

  async load(page = this.page()?.page ?? 1) {
    const id = this.id; if (id == null) return;
    const version = ++this.loadVersion; this.loading.set(true); this.error.set('');
    try {
      const result = await this.api.getComments(id, page);
      if (id !== this.id || version !== this.loadVersion) return;
      this.page.set(result);
      if (!result.canWriteInternal) { this.isInternal.set(false); this.selected.set([]); }
    } catch {
      if (id === this.id && version === this.loadVersion) {
        this.page.set(null); this.error.set('Không tải được bình luận. Vui lòng thử lại.');
      }
    } finally { if (id === this.id && version === this.loadVersion) this.loading.set(false); }
  }
  setVisibility(value: boolean) {
    this.isInternal.set(value); this.selected.set([]); this.candidates.set([]);
    void this.findCandidates(1);
  }
  reply(comment: TaskComment) {
    this.replyTo.set(comment); this.isInternal.set(comment.isInternal);
    this.selected.set([]); this.candidates.set([]); void this.findCandidates(1);
  }
  cancelReply() { this.replyTo.set(null); }
  async findCandidates(page = 1) {
    const id = this.id; if (id == null) return;
    const version = ++this.candidateVersion; this.candidateLoading.set(true); this.candidateError.set('');
    try {
      const result = await this.api.getMentionCandidates(id, this.isInternal(), this.search(), page);
      if (id !== this.id || version !== this.candidateVersion) return;
      this.candidates.set(result.items); this.candidatePage.set(result.page); this.candidateTotal.set(result.total);
    } catch {
      if (id === this.id && version === this.candidateVersion) {
        this.candidates.set([]); this.candidateError.set('Chưa tải được người có quyền xem. Hãy thử lại.');
      }
    } finally { if (id === this.id && version === this.candidateVersion) this.candidateLoading.set(false); }
  }
  isSelected(id: string) { return this.selected().some(user => user.id === id); }
  select(user: TaskCommentUser) {
    this.selected.update(users => users.some(item => item.id === user.id)
      ? users.filter(item => item.id !== user.id) : users.length < 50 ? [...users, user] : users);
  }
  async send() {
    const id = this.id; const content = this.draft();
    if (id == null || this.posting() || !content.trim() || content.length > 10000) return;
    this.posting.set(true); this.error.set(''); this.notice.set('');
    try {
      await this.api.addComment(id, { content, isInternal: this.isInternal(), parentCommentId: this.replyTo()?.id ?? null,
        mentionedUserIds: this.selected().map(user => user.id) });
      if (id !== this.id) return;
      // Do not retry a confirmed insert if the subsequent list refresh fails.
      this.draft.set(''); this.replyTo.set(null); this.selected.set([]);
      this.notice.set('Đã gửi bình luận.'); this.saved.emit(); await this.load(1);
    } catch (error) {
      if (id !== this.id) return;
      this.error.set(error instanceof HttpErrorResponse && error.status === 409
        ? 'Chưa gửi: người được nhắc hoặc bình luận gốc không còn phù hợp. Hãy kiểm tra lại.'
        : error instanceof HttpErrorResponse && error.status === 403
          ? 'Bạn không có quyền gửi bình luận với chế độ này.'
          : 'Chưa xác nhận được việc gửi bình luận. Nội dung đã được giữ lại.');
    } finally { if (id === this.id) this.posting.set(false); }
  }
}
