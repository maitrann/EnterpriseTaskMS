import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { TaskCommentsComponent } from './task-comments.component';
import { TaskApiClient } from '../../../../core/services/task-api.client';
import { TaskComment, TaskCommentPage } from '../../../../core/models/task-comment.model';

const comment: TaskComment = { id: 'comment-id', taskId: 'task-a', authorId: 'author', authorName: 'Nguyễn An',
  content: '<script>window.p201Executed=true</script><img src=x onerror="alert(1)">',
  createdAt: '2026-10-28T08:00:00Z', isInternal: true };
const page: TaskCommentPage = { items: [comment], total: 1, page: 1, pageSize: 25, canWrite: true, canWriteInternal: true };

describe('P2-01 task comments', () => {
  const api = { getComments: vi.fn(), addComment: vi.fn() };
  beforeEach(() => {
    vi.resetAllMocks(); api.getComments.mockResolvedValue(page);
    TestBed.configureTestingModule({ imports: [TaskCommentsComponent], providers: [{ provide: TaskApiClient, useValue: api }] });
  });
  async function setup() {
    const fixture = TestBed.createComponent(TaskCommentsComponent);
    fixture.componentRef.setInput('taskId', 'task-a'); fixture.detectChanges();
    await fixture.whenStable(); fixture.detectChanges(); return fixture;
  }
  it('renders HTML/XSS as literal text with canonical author/time/visibility', async () => {
    const fixture = await setup(); const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.comment-content')?.textContent).toBe(comment.content);
    expect(el.querySelector('script, img')).toBeNull();
    expect(el.textContent).toContain('Nguyễn An'); expect(el.textContent).toContain('Nội bộ');
    expect(el.querySelector('time')?.textContent).toContain('28/10/2026');
    expect((window as unknown as {p201Executed?: boolean}).p201Executed).toBeUndefined();
  });
  it('keeps the draft on rejection and prevents duplicate submissions while pending', async () => {
    const fixture = await setup(); const c = fixture.componentInstance;
    c.draft.set('Nội dung có dấu'); c.isInternal.set(true);
    let reject!: (error: unknown) => void;
    api.addComment.mockReturnValue(new Promise((_, r) => reject = r));
    const pending = c.send(); await c.send();
    expect(api.addComment).toHaveBeenCalledTimes(1);
    expect(api.addComment).toHaveBeenCalledWith('task-a', { content: 'Nội dung có dấu', isInternal: true });
    reject(new HttpErrorResponse({ status: 409 })); await pending;
    expect(c.draft()).toBe('Nội dung có dấu');
    expect(c.error()).toContain('Nội dung đã được giữ lại'); expect(c.posting()).toBe(false);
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

});
