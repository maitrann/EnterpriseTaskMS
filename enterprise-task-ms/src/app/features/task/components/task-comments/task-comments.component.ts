import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, ElementRef, EventEmitter, Input, OnDestroy, Output, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { EntityId } from '../../../../core/models/common-id.model';
import { TaskComment, TaskCommentPage, TaskCommentUser } from '../../../../core/models/task-comment.model';
import { initials, mentionAt, mentionParts, timeAgo } from '../../../../core/utils/mention';
import { labelClass } from '../../../../core/utils/task-label';
import { ConfirmService } from '../../../../core/services/confirm.service';
import { TaskApiClient } from '../../../../core/services/task-api.client';

@Component({
  selector: 'app-task-comments', standalone: true, imports: [CommonModule, FormsModule],
  templateUrl: './task-comments.component.html', styleUrl: './task-comments.component.scss'
})
export class TaskCommentsComponent implements OnDestroy {
  private readonly api = inject(TaskApiClient);
  private readonly confirm = inject(ConfirmService);
  private id: EntityId | null = null;
  private loadVersion = 0;
  private candidateVersion = 0;
  @Input({ required: true }) set taskId(value: EntityId) {
    if (value === this.id) return;
    this.id = value; this.page.set(null); this.draft.set(''); this.replyTo.set(null);
    this.isInternal.set(false); this.selected.set([]); this.candidates.set([]); this.search.set('');
    this.posting.set(false); this.error.set(''); this.notice.set(''); this.editing.set(null);
    this.candidateVersion++; this.candidatePage.set(1); this.candidateTotal.set(0);
    this.candidateLoading.set(false); this.candidateError.set('');
    this.closeMentions(); this.loadingOlder.set(false); this.olderError.set('');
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

  private readonly editor = viewChild<ElementRef<HTMLTextAreaElement>>('editor');
  readonly loadingOlder = signal(false);
  readonly olderError = signal('');
  readonly hasOlder = computed(() => { const page = this.page(); return !!page && page.items.length < page.total; });
  /** Where the "@" being completed starts; null while no list is open. */
  readonly mentionStart = signal<number | null>(null);
  readonly activeCandidate = signal(0);
  readonly suggestions = computed(() => this.candidates().filter((user) => !this.isSelected(user.id)).slice(0, 6));
  private searchTimer?: ReturnType<typeof setTimeout>;

  /** The comment being corrected, and its new words. */
  readonly editing = signal<{ id: string; text: string } | null>(null);
  readonly unsavedEdit = computed(() => {
    const editing = this.editing(), original = this.page()?.items.find((item) => item.id === editing?.id);
    return editing && editing.text !== original?.content ? editing.text : '';
  });
  startEdit(comment: TaskComment) { this.error.set(''); this.notice.set(''); this.editing.set({ id: comment.id, text: comment.content }); }
  onEditKey(event: KeyboardEvent, comment: TaskComment) {
    // Escape leaves the correction, not the whole window.
    if (event.key === 'Escape') { event.preventDefault(); event.stopPropagation(); this.editing.set(null); }
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) { event.preventDefault(); void this.saveEdit(comment); }
  }
  async saveEdit(comment: TaskComment) {
    const text = this.editing()?.text ?? '';
    if (!text.trim() || text.length > 10000) return;
    if (text === comment.content) { this.editing.set(null); return; }
    // Taking a name out of the text takes the mention away; people named without "@" in the text stay.
    const mentionedUserIds = comment.mentionedUsers.filter((user) => !comment.content.includes(`@${user.name}`) || text.includes(`@${user.name}`)).map((user) => user.id);
    await this.change(() => this.api.updateComment(this.id!, comment.id, { content: text, mentionedUserIds }), 'Đã sửa bình luận.', () => this.editing.set(null));
  }
  async remove(comment: TaskComment) {
    if (!(await this.confirm.ask({ title: 'Xóa bình luận?', message: 'Nội dung sẽ bị xóa hẳn và không khôi phục được. Các câu trả lời vẫn được giữ lại.', confirm: 'Xóa' }))) return;
    await this.change(() => this.api.deleteComment(this.id!, comment.id), 'Đã xóa bình luận.');
  }
  private async change(action: () => Promise<void>, done: string, after?: () => void) {
    const id = this.id;
    if (id == null || this.posting()) return;
    this.posting.set(true); this.error.set(''); this.notice.set('');
    try {
      await action();
      if (id !== this.id) return;
      after?.(); this.notice.set(done); this.saved.emit(); await this.load(1);
    } catch {
      if (id === this.id) this.error.set('Chưa lưu được thay đổi. Nội dung vẫn còn đây, hãy thử lại.');
    } finally { if (id === this.id) this.posting.set(false); }
  }

  readonly initials = initials;
  readonly timeAgo = timeAgo;
  readonly labelClass = labelClass;
  parts(comment: TaskComment) { return mentionParts(comment.content, comment.mentionedUsers.map((user) => user.name ?? '')); }
  /** Older comments may mention people without writing their names. */
  unnamed(comment: TaskComment) { return comment.mentionedUsers.filter((user) => !comment.content.includes(`@${user.name}`)); }
  parentOf(comment: TaskComment) { return this.page()?.items.find((item) => item.id === comment.parentCommentId); }

  onType(value: string, caret: number) {
    const before = this.draft();
    this.draft.set(value);
    // Deleting a name from the text also takes the person off the list.
    this.selected.update((users) => users.filter((user) => !before.includes(`@${user.name}`) || value.includes(`@${user.name}`)));
    const mention = mentionAt(value, caret);
    if (!mention || this.selected().some((user) => value.startsWith(`@${user.name}`, mention.start))) { this.closeMentions(); return; }
    clearTimeout(this.searchTimer);
    this.mentionStart.set(mention.start);
    this.activeCandidate.set(0);
    this.search.set(mention.query);
    this.searchTimer = setTimeout(() => void this.findCandidates(1), 200);
  }
  onKey(event: KeyboardEvent) {
    if (event.isComposing) return;
    const options = this.suggestions();
    if (this.mentionStart() !== null) {
      if (event.key === 'Escape') { event.preventDefault(); event.stopPropagation(); this.closeMentions(); return; }
      if (options.length && (event.key === 'ArrowDown' || event.key === 'ArrowUp')) {
        event.preventDefault();
        this.activeCandidate.update((index) => (index + (event.key === 'ArrowDown' ? 1 : options.length - 1)) % options.length);
        return;
      }
      if (options.length && (event.key === 'Enter' || event.key === 'Tab') && !event.ctrlKey && !event.metaKey) {
        event.preventDefault();
        this.mention(options[this.activeCandidate()] ?? options[0]);
        return;
      }
    }
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) { event.preventDefault(); void this.send(); }
  }
  /** The @ button does what typing "@" does. */
  startMention() {
    const text = this.draft();
    const element = this.editor()?.nativeElement;
    const caret = element && document.activeElement === element ? element.selectionStart : text.length;
    const insert = !caret || /\s$/.test(text.slice(0, caret)) ? '@' : ' @';
    this.onType(text.slice(0, caret) + insert + text.slice(caret), caret + insert.length);
    this.focusEditor(caret + insert.length);
  }
  mention(user: TaskCommentUser) {
    const start = this.mentionStart();
    if (start === null) return;
    const text = this.draft();
    const name = `@${user.name ?? 'Người dùng'} `;
    const end = start + 1 + this.search().length;
    this.draft.set(text.slice(0, start) + name + text.slice(end).replace(/^ /, ''));
    if (!this.isSelected(user.id)) this.select(user);
    this.closeMentions();
    this.focusEditor(start + name.length);
  }
  /** Takes the person off the list and out of the text. */
  dropMention(user: TaskCommentUser) {
    this.selected.update((users) => users.filter((item) => item.id !== user.id));
    this.draft.update((text) => text.split(`@${user.name} `).join('').split(`@${user.name}`).join(''));
    this.focusEditor();
  }
  closeMentions() { clearTimeout(this.searchTimer); this.mentionStart.set(null); }
  private focusEditor(caret?: number) {
    const element = this.editor()?.nativeElement;
    if (!element) return;
    // Written at once: waiting for the next render would lose the keys typed right after choosing a name.
    element.value = this.draft();
    element.focus();
    if (caret !== undefined) element.setSelectionRange(caret, caret);
  }
  ngOnDestroy() { this.id = null; clearTimeout(this.searchTimer); }

  async loadOlder() {
    const id = this.id; const current = this.page();
    if (id == null || !current || this.loadingOlder()) return;
    const version = this.loadVersion;
    this.loadingOlder.set(true); this.olderError.set('');
    try {
      // New comments shift the pages, so the next page is worked out from what is shown and repeats are dropped.
      const next = await this.api.getComments(id, Math.floor(current.items.length / current.pageSize) + 1);
      if (id !== this.id || version !== this.loadVersion) return;
      const known = new Set(current.items.map((item) => item.id));
      const added = next.items.filter((item) => !known.has(item.id));
      this.page.set({ ...current, total: added.length ? next.total : current.items.length, items: [...current.items, ...added] });
    } catch {
      if (id === this.id) this.olderError.set('Không tải được bình luận cũ hơn. Vui lòng thử lại.');
    } finally { if (id === this.id) this.loadingOlder.set(false); }
  }

  async load(page = 1) {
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
    this.selected.set([]); this.candidates.set([]); this.closeMentions();
    this.focusEditor();
    this.editor()?.nativeElement.scrollIntoView?.({ block: 'center', behavior: 'smooth' });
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
    this.closeMentions();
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
