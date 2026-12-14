import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../constants/app.constants';
import { AppNotification, NotificationPage } from '../models/notification.model';

/** REST client for the signed-in user's own notifications (P2-04). */
@Injectable({ providedIn: 'root' })
export class NotificationService {
  private readonly http = inject(HttpClient);
  private readonly base = `${API_BASE_URL}/notifications`;

  list(page = 1, pageSize = 10, unreadOnly = false): Promise<NotificationPage> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (unreadOnly) params = params.set('unreadOnly', true);
    return firstValueFrom(this.http.get<NotificationPage>(this.base, { params }));
  }

  async unreadCount(): Promise<number> {
    return (await firstValueFrom(this.http.get<{ count: number }>(`${this.base}/unread-count`))).count;
  }

  async markRead(id: string): Promise<void> {
    await firstValueFrom(this.http.post<void>(`${this.base}/${encodeURIComponent(id)}/read`, null));
  }

  async markAllRead(): Promise<number> {
    return (await firstValueFrom(this.http.post<{ updated: number }>(`${this.base}/read-all`, null))).updated;
  }
}

/** Where a notification leads. Null when the target is no longer reachable (access lost / unknown type). */
export function notificationLink(item: AppNotification): { path: string[]; queryParams?: Record<string, string> } | null {
  if (item.taskId) return { path: ['/tasks'], queryParams: { taskId: item.taskId } };
  if (item.requestId) return { path: ['/inter-department-requests'], queryParams: { requestId: item.requestId } };
  return null;
}

/** Compact Vietnamese relative time ("vừa xong", "5 phút trước", "3 giờ trước", "2 ngày trước", then the date). */
export function relativeTime(iso: string, now: Date = new Date()): string {
  const seconds = Math.max(0, Math.round((now.getTime() - new Date(iso).getTime()) / 1000));
  if (seconds < 60) return 'vừa xong';
  const minutes = Math.floor(seconds / 60);
  if (minutes < 60) return `${minutes} phút trước`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours} giờ trước`;
  const days = Math.floor(hours / 24);
  if (days < 7) return `${days} ngày trước`;
  return new Date(iso).toLocaleDateString('vi-VN');
}
