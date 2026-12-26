import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { NotificationBellComponent } from './notification-bell.component';
import { NotificationService, notificationLink, relativeTime } from '../../core/services/notification.service';
import { AppNotification } from '../../core/models/notification.model';
import { RealtimeNotificationService } from '../../core/services/realtime-notification.service';
import { Subject } from 'rxjs';

const base: AppNotification = {
  id: 'n1', type: 'task_status_changed', title: 'Trạng thái công việc đã thay đổi', referenceType: 'task', referenceId: 't1',
  taskId: 't1', taskCode: 'TASK-1', requestId: null, actorId: 'u1', actorName: 'Quản trị', isRead: false, readAt: null,
  createdAt: '2026-12-14T08:00:00Z'
};

describe('Notification bell (P2-04)', () => {
  const api = { list: vi.fn(), unreadCount: vi.fn(), markRead: vi.fn(), markAllRead: vi.fn() };
  const router = { navigate: vi.fn() };
  let realtime: { created$: Subject<string>; reconnected$: Subject<void>; start: ReturnType<typeof vi.fn>; stop: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    vi.resetAllMocks();
    api.unreadCount.mockResolvedValue(3);
    realtime = { created$: new Subject<string>(), reconnected$: new Subject<void>(), start: vi.fn(), stop: vi.fn() };
    TestBed.configureTestingModule({
      imports: [NotificationBellComponent],
      providers: [
        { provide: NotificationService, useValue: api },
        { provide: Router, useValue: router },
        { provide: RealtimeNotificationService, useValue: realtime }
      ]
    });
  });

  it('starts the shared realtime connection and stops it on destroy', async () => {
    const fixture = await create();
    expect(realtime.start).toHaveBeenCalledTimes(1);
    fixture.destroy();
    expect(realtime.stop).toHaveBeenCalledTimes(1);
  });

  it('a live event bumps the badge at once, then takes the server count', async () => {
    const fixture = await create();
    const bell = fixture.componentInstance;
    api.unreadCount.mockReturnValueOnce(new Promise(() => undefined)); // server answer still pending
    realtime.created$.next('n9');
    expect(bell.unread()).toBe(4);
    api.unreadCount.mockResolvedValue(5);
    realtime.reconnected$.next();
    await fixture.whenStable();
    expect(bell.unread()).toBe(5);
  });

  it('marks deadline reminders, which have no sender', async () => {
    const reminder = { ...base, actorId: null, actorName: null };
    api.list.mockResolvedValue({ items: [{ ...reminder, id: 'a', type: 'task_due_soon', title: 'Công việc còn 3 ngày là đến hạn' },
      { ...reminder, id: 'b', type: 'task_overdue', title: 'Công việc đã quá hạn' }, base], page: 1, pageSize: 10, totalItems: 3, totalPages: 1 });
    const fixture = await create();
    await fixture.componentInstance.toggle(); fixture.detectChanges();
    const tags = [...(fixture.nativeElement as HTMLElement).querySelectorAll('.tag')].map((tag) => tag.textContent);
    expect(tags).toEqual(['Nhắc hạn', 'Quá hạn']);
  });

  it('reloads the open list when a live event arrives', async () => {
    api.list.mockResolvedValue({ items: [base], page: 1, pageSize: 10, totalItems: 1, totalPages: 1 });
    const fixture = await create();
    await fixture.componentInstance.toggle();
    api.list.mockClear();
    realtime.created$.next('n2');
    await fixture.whenStable();
    expect(api.list).toHaveBeenCalledWith(1, 10);
  });

  afterEach(() => TestBed.resetTestingModule());

  const create = async () => {
    const fixture = TestBed.createComponent(NotificationBellComponent);
    await fixture.whenStable();
    return fixture;
  };

  it('shows the real unread count instead of a hard-coded badge', async () => {
    const fixture = await create();
    fixture.detectChanges();
    expect(fixture.componentInstance.unread()).toBe(3);
    expect(fixture.nativeElement.querySelector('[data-testid="notification-badge"]').textContent.trim()).toBe('3');
  });

  it('hides the badge at zero and caps it at 99+', async () => {
    api.unreadCount.mockResolvedValue(0);
    const fixture = await create();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('[data-testid="notification-badge"]')).toBeNull();
    fixture.componentInstance.unread.set(250);
    expect(fixture.componentInstance.badge()).toBe('99+');
  });

  it('opens with page 1, appends on load more and shows the empty state', async () => {
    api.list.mockResolvedValueOnce({ items: [base], page: 1, pageSize: 10, totalItems: 2, totalPages: 1 })
      .mockResolvedValueOnce({ items: [{ ...base, id: 'n2' }], page: 2, pageSize: 10, totalItems: 2, totalPages: 1 });
    const fixture = await create();
    const bell = fixture.componentInstance;
    await bell.toggle();
    expect(api.list).toHaveBeenCalledWith(1, 10);
    expect(bell.hasMore()).toBe(true);
    bell.loadMore();
    await fixture.whenStable();
    expect(bell.items().map((n) => n.id)).toEqual(['n1', 'n2']);
    expect(bell.hasMore()).toBe(false);

    api.list.mockResolvedValueOnce({ items: [], page: 1, pageSize: 10, totalItems: 0, totalPages: 0 });
    await bell.load(1);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Bạn chưa có thông báo nào.');
  });

  it('shows an error state with retry when the list fails', async () => {
    api.list.mockRejectedValue(new Error('down'));
    const fixture = await create();
    await fixture.componentInstance.toggle();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('[role="alert"]').textContent).toContain('Không tải được thông báo');
  });

  it('marks an unread item read, decrements the badge and navigates to the task', async () => {
    api.markRead.mockResolvedValue(undefined);
    const fixture = await create();
    const bell = fixture.componentInstance;
    bell.items.set([base]);
    await bell.openItem(base);
    expect(api.markRead).toHaveBeenCalledWith('n1');
    expect(bell.unread()).toBe(2);
    expect(bell.items()[0].isRead).toBe(true);
    expect(router.navigate).toHaveBeenCalledWith(['/tasks'], { queryParams: { taskId: 't1' } });
  });

  it('does not navigate when the target is no longer reachable', async () => {
    const fixture = await create();
    await fixture.componentInstance.openItem({ ...base, isRead: true, taskId: null, taskCode: null });
    expect(api.markRead).not.toHaveBeenCalled();
    expect(router.navigate).not.toHaveBeenCalled();
  });

  it('mark all read clears the badge and every item', async () => {
    api.markAllRead.mockResolvedValue(3);
    const fixture = await create();
    const bell = fixture.componentInstance;
    bell.items.set([base, { ...base, id: 'n2' }]);
    await bell.markAll();
    expect(bell.unread()).toBe(0);
    expect(bell.items().every((n) => n.isRead)).toBe(true);
  });
});

describe('notification helpers', () => {
  it('links tasks and requests, and nothing else', () => {
    expect(notificationLink(base)).toEqual({ path: ['/tasks'], queryParams: { taskId: 't1' } });
    expect(notificationLink({ ...base, taskId: null, requestId: 'r1' }))
      .toEqual({ path: ['/inter-department-requests'], queryParams: { requestId: 'r1' } });
    expect(notificationLink({ ...base, taskId: null })).toBeNull();
  });

  it('formats relative time in Vietnamese', () => {
    const now = new Date('2026-12-14T10:00:00Z');
    expect(relativeTime('2026-12-14T09:59:30Z', now)).toBe('vừa xong');
    expect(relativeTime('2026-12-14T09:55:00Z', now)).toBe('5 phút trước');
    expect(relativeTime('2026-12-14T07:00:00Z', now)).toBe('3 giờ trước');
    expect(relativeTime('2026-12-12T10:00:00Z', now)).toBe('2 ngày trước');
  });
});
