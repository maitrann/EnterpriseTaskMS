import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { TaskCommentsComponent } from './task-comments.component';
import { ConfirmService } from '../../../../core/services/confirm.service';
import { TaskApiClient } from '../../../../core/services/task-api.client';
import { TaskComment, TaskCommentPage } from '../../../../core/models/task-comment.model';

const comment: TaskComment = { id: 'comment-id', taskId: 'task-a', authorId: 'author', authorName: 'Nguyễn An',
  content: '<script>window.p201Executed=true</script><img src=x onerror="alert(1)">',
  createdAt: '2026-10-28T08:00:00Z', isInternal: true, parentCommentId: null,
  mentionedUsers: [{ id: 'eligible', name: 'Trần Bình' }], editedAt: null, isDeleted: false, canEdit: false, canDelete: false };
const page: TaskCommentPage = { items: [comment], total: 1, page: 1, pageSize: 25, canWrite: true, canWriteInternal: true };

describe('P2-01 task comments', () => {
  const api = { getComments: vi.fn(), addComment: vi.fn(), getMentionCandidates: vi.fn(), updateComment: vi.fn(), deleteComment: vi.fn() };
  beforeEach(() => {
    vi.resetAllMocks(); api.getComments.mockResolvedValue(page);
    api.getMentionCandidates.mockResolvedValue({ items: [{ id: 'eligible', name: 'Trần Bình' }], page: 1, pageSize: 25, total: 1 });
    TestBed.configureTestingModule({ imports: [TaskCommentsComponent], providers: [{ provide: TaskApiClient, useValue: api }] });
  });
  async function setup() {
    const fixture = TestBed.createComponent(TaskCommentsComponent);
    fixture.componentRef.setInput('taskId', 'task-a'); fixture.detectChanges();
    await fixture.whenStable(); fixture.detectChanges(); return fixture;
  }
  it('renders HTML/XSS as literal text with canonical author/time/visibility/mentions', async () => {
    const fixture = await setup(); const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.comment-content')?.textContent).toBe(comment.content);
    expect(el.querySelector('script, img')).toBeNull();
    expect(el.textContent).toContain('Nguyễn An'); expect(el.textContent).toContain('Nội bộ');
    expect(el.textContent).toContain('@Trần Bình'); expect(el.querySelector('time')?.textContent).toContain('28/10/2026');
    expect((window as unknown as {p201Executed?: boolean}).p201Executed).toBeUndefined();
  });
  it('corrects a comment with only the people still named, and deletes only after a yes', async () => {
    const own = { ...comment, content: 'Nhờ @Trần Bình xem', canEdit: true, canDelete: true };
    api.getComments.mockResolvedValue({ ...page, items: [own, { ...comment, id: 'gone', content: '', isDeleted: true }] });
    const fixture = await setup(); const c = fixture.componentInstance; const el = fixture.nativeElement as HTMLElement;
    const press = (label: string) => { [...el.querySelectorAll('button')].find((button) => button.textContent!.trim() === label)!.click(); fixture.detectChanges(); };
    expect(el.textContent).toContain('Bình luận đã bị xóa.');
    expect([...el.querySelectorAll('.own button')].map((button) => button.textContent)).toEqual(['Trả lời', 'Sửa', 'Xóa']);
    press('Sửa'); expect(c.unsavedEdit()).toBe('');
    c.editing.set({ id: own.id, text: 'Không cần nữa' }); expect(c.unsavedEdit()).toBe('Không cần nữa');
    api.updateComment.mockRejectedValueOnce(new HttpErrorResponse({ status: 500 })); await c.saveEdit(own);
    expect(c.editing()?.text).toBe('Không cần nữa'); expect(c.error()).toContain('Chưa lưu được');
    await c.saveEdit(own);
    expect(api.updateComment).toHaveBeenLastCalledWith('task-a', 'comment-id', { content: 'Không cần nữa', mentionedUserIds: [] }); expect(c.editing()).toBeNull();
    const confirm = TestBed.inject(ConfirmService);
    let pending = c.remove(own); confirm.answer(false); await pending; expect(api.deleteComment).not.toHaveBeenCalled();
    pending = c.remove(own); confirm.answer(true); await pending; expect(api.deleteComment).toHaveBeenCalledWith('task-a', 'comment-id');
  });
  it('keeps the draft and selections on rejection and prevents duplicate submissions while pending', async () => {
    const fixture = await setup(); const c = fixture.componentInstance;
    c.draft.set('Nội dung có dấu'); c.reply(comment); c.select(comment.mentionedUsers[0]);
    let reject!: (error: unknown) => void;
    api.addComment.mockReturnValue(new Promise((_, r) => reject = r));
    const pending = c.send(); await c.send();
    expect(api.addComment).toHaveBeenCalledTimes(1);
    expect(api.addComment).toHaveBeenCalledWith('task-a', { content: 'Nội dung có dấu', isInternal: true, parentCommentId: 'comment-id', mentionedUserIds: ['eligible'] });
    reject(new HttpErrorResponse({ status: 409 })); await pending;
    expect(c.draft()).toBe('Nội dung có dấu'); expect(c.selected()).toHaveLength(1); expect(c.replyTo()?.id).toBe('comment-id');
    expect(c.error()).toContain('người được nhắc'); expect(c.posting()).toBe(false);
  });
  it('clears only after confirmed creation and does not resend after a list-refresh failure', async () => {
    const fixture = await setup(); const c = fixture.componentInstance; c.draft.set('Đã gửi');
    api.addComment.mockResolvedValue(comment); api.getComments.mockRejectedValueOnce(new Error('offline'));
    const saved = vi.fn(); c.saved.subscribe(saved); await c.send();
    expect(c.draft()).toBe(''); expect(c.notice()).toBe('Đã gửi bình luận.'); expect(c.error()).toContain('Không tải được');
    expect(saved).toHaveBeenCalledTimes(1); expect(api.addComment).toHaveBeenCalledTimes(1);
  });
  it('ignores stale paged responses after switching task and uses server capabilities', async () => {
    const fixture = await setup(); const c = fixture.componentInstance;
    let resolve!: (value: TaskCommentPage) => void;
    api.getComments.mockReturnValueOnce(new Promise(r => resolve = r));
    const old = c.load(2);
    api.getComments.mockResolvedValueOnce({ ...page, items: [], canWrite: false, canWriteInternal: false });
    fixture.componentRef.setInput('taskId', 'task-b'); fixture.detectChanges(); await fixture.whenStable();
    resolve({ ...page, page: 2 }); await old; fixture.detectChanges();
    expect(c.page()?.page).toBe(1); expect(c.page()?.items).toEqual([]);
    expect(fixture.nativeElement.querySelector('fieldset')).toBeNull();
    expect(api.getComments).toHaveBeenLastCalledWith('task-b', 1);
  });
  it('completes a name typed after @ and forgets it when the text is deleted', async () => {
    const fixture = await setup(); const c = fixture.componentInstance;
    vi.useFakeTimers();
    try { c.onType('Nhờ @Bì', 7); await vi.advanceTimersByTimeAsync(250); } finally { vi.useRealTimers(); }
    expect(api.getMentionCandidates).toHaveBeenLastCalledWith('task-a', false, 'Bì', 1);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelectorAll('.candidate')).toHaveLength(1);
    c.onKey(new KeyboardEvent('keydown', { key: 'Enter' }));
    expect([c.draft(), c.selected().map((user) => user.id), c.mentionStart()]).toEqual(['Nhờ @Trần Bình ', ['eligible'], null]);
    // The box itself must have the name already, or fast typing would overwrite it.
    const box = fixture.nativeElement.querySelector('textarea') as HTMLTextAreaElement;
    expect([box.value, box.selectionStart]).toEqual(['Nhờ @Trần Bình ', 15]);
    c.onType('Nhờ @Trần Bìn', 13);
    expect(c.selected()).toEqual([]);
  });
  it('adds older comments below, without repeating the ones already shown', async () => {
    api.getComments.mockResolvedValueOnce({ ...page, total: 2, pageSize: 1 });
    const fixture = await setup(); const c = fixture.componentInstance;
    expect(c.hasOlder()).toBe(true);
    api.getComments.mockResolvedValueOnce({ ...page, total: 2, pageSize: 1, page: 2, items: [comment, { ...comment, id: 'older', content: 'Cũ hơn' }] });
    await c.loadOlder();
    expect(api.getComments).toHaveBeenLastCalledWith('task-a', 2);
    expect(c.page()?.items.map((item) => item.id)).toEqual(['comment-id', 'older']);
    expect(c.hasOlder()).toBe(false);
  });
  it('limits the picker to server candidates, dedupes selections and clears them when visibility changes', async () => {
    const fixture = await setup(); const c = fixture.componentInstance;
    c.search.set('Bình'); await c.findCandidates();
    expect(api.getMentionCandidates).toHaveBeenLastCalledWith('task-a', false, 'Bình', 1);
    c.select(c.candidates()[0]); expect(c.selected()).toHaveLength(1);
    c.select(c.candidates()[0]); expect(c.selected()).toHaveLength(0);
    c.select(c.candidates()[0]); c.setVisibility(true); await fixture.whenStable();
    expect(c.selected()).toHaveLength(0);
    expect(api.getMentionCandidates).toHaveBeenLastCalledWith('task-a', true, 'Bình', 1);
  });
});
