import { Component, DestroyRef, ElementRef, HostListener, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';

import { AppNotification } from '../../core/models/notification.model';
import { NotificationService, notificationLink, relativeTime } from '../../core/services/notification.service';
import { RealtimeNotificationService } from '../../core/services/realtime-notification.service';

/** Fallback refresh of the unread badge in case realtime events are missed. */
export const NOTIFICATION_POLL_MS = 60_000;
const PAGE_SIZE = 10;

@Component({
  selector: 'app-notification-bell',
  standalone: true,
  templateUrl: './notification-bell.component.html',
  styleUrl: './notification-bell.component.scss'
})
export class NotificationBellComponent {
  private readonly api = inject(NotificationService);
  private readonly router = inject(Router);
  private readonly host = inject(ElementRef<HTMLElement>);

  readonly open = signal(false);
  readonly unread = signal(0);
  readonly items = signal<AppNotification[]>([]);
  readonly totalItems = signal(0);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly page = signal(0);
  readonly hasMore = computed(() => this.items().length < this.totalItems());
  readonly badge = computed(() => (this.unread() > 99 ? '99+' : String(this.unread())));
  readonly relativeTime = relativeTime;

  constructor() {
    void this.refreshCount();
    // Live events first; polling stays as a safety net if the realtime channel is unavailable.
    const realtime = inject(RealtimeNotificationService);
    const created = realtime.created$.subscribe(() => this.onRealtimeEvent());
    const reconnected = realtime.reconnected$.subscribe(() => void this.refreshCount());
    realtime.start();
    const timer = setInterval(() => void this.refreshCount(), NOTIFICATION_POLL_MS);
    inject(DestroyRef).onDestroy(() => {
      clearInterval(timer);
      created.unsubscribe();
      reconnected.unsubscribe();
      realtime.stop();
    });
  }

  private onRealtimeEvent() {
    this.unread.update((n) => n + 1);
    if (this.open()) void this.load(1);
    else void this.refreshCount();
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: Event) {
    if (this.open() && !this.host.nativeElement.contains(event.target as Node)) this.open.set(false);
  }

  @HostListener('window:focus')
  onFocus() {
    void this.refreshCount();
  }

  async refreshCount() {
    try { this.unread.set(await this.api.unreadCount()); } catch { /* badge keeps its last value */ }
  }

  async toggle() {
    const next = !this.open();
    this.open.set(next);
    if (next) await this.load(1);
  }

  async load(page: number) {
    this.loading.set(true);
    this.error.set('');
    try {
      const result = await this.api.list(page, PAGE_SIZE);
      this.items.set(page === 1 ? result.items : [...this.items(), ...result.items]);
      this.totalItems.set(result.totalItems);
      this.page.set(page);
      if (page === 1) void this.refreshCount();
    } catch {
      this.error.set('Không tải được thông báo. Vui lòng thử lại.');
    } finally {
      this.loading.set(false);
    }
  }

  loadMore() {
    if (!this.loading() && this.hasMore()) void this.load(this.page() + 1);
  }

  async openItem(item: AppNotification) {
    if (!item.isRead) {
      try {
        await this.api.markRead(item.id);
        this.items.update((list) => list.map((n) => (n.id === item.id ? { ...n, isRead: true } : n)));
        this.unread.update((n) => Math.max(0, n - 1));
      } catch { /* navigation still proceeds; the badge corrects itself on the next refresh */ }
    }
    const link = notificationLink(item);
    if (!link) return;
    this.open.set(false);
    await this.router.navigate(link.path, { queryParams: link.queryParams });
  }

  async markAll() {
    try {
      await this.api.markAllRead();
      this.items.update((list) => list.map((n) => ({ ...n, isRead: true })));
      this.unread.set(0);
    } catch {
      this.error.set('Không đánh dấu được. Vui lòng thử lại.');
    }
  }

  isReachable(item: AppNotification) {
    return notificationLink(item) !== null;
  }
}
