import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL } from '../constants/app.constants';
import { EntityId } from '../models/common-id.model';

export type RepeatKind = 'weekly' | 'monthly';
export interface TaskTemplateContent {
  title: string;
  description?: string | null;
  taskType?: string | null;
  projectId?: EntityId | null;
  assigneeId?: EntityId | null;
  collaboratorIds?: EntityId[] | null;
  watcherIds?: EntityId[] | null;
  priorityId?: number | null;
  urgencyLevel?: string | null;
  estimatedHours?: number | null;
  dueInDays?: number | null;
  tags?: string[] | null;
}
export interface TaskTemplateInput { name: string; departmentId: number; content: TaskTemplateContent; repeatKind: RepeatKind | null; repeatDay: number | null; }
export interface TaskTemplate extends TaskTemplateInput {
  id: string;
  departmentName: string;
  canManage: boolean;
  /** Title and dates for a task created today, worked out by the server. */
  suggested: { title: string; startDate: string; dueDate: string | null };
  nextRun: string | null;
  savedByName: string | null;
  lastRun: { date: string; failed: boolean; taskId: string | null } | null;
}

@Injectable({ providedIn: 'root' })
export class TaskTemplateService {
  private readonly http = inject(HttpClient);
  private readonly url = `${API_BASE_URL}/task-templates`;

  list() { return firstValueFrom(this.http.get<TaskTemplate[]>(this.url)); }
  save(id: string | null, input: TaskTemplateInput) {
    return firstValueFrom(id ? this.http.put<void>(`${this.url}/${id}`, input) : this.http.post<void>(this.url, input));
  }
  delete(id: string) { return firstValueFrom(this.http.delete<void>(`${this.url}/${id}`)); }
}

export const WEEKDAYS = ['Thứ Hai', 'Thứ Ba', 'Thứ Tư', 'Thứ Năm', 'Thứ Sáu', 'Thứ Bảy', 'Chủ nhật'];

export function repeatLabel(kind: RepeatKind | null, day: number | null): string {
  if (!kind || !day) return 'Không lặp lại';
  if (kind === 'weekly') return `${WEEKDAYS[day - 1]} hằng tuần`;
  return day > 28 ? `Ngày ${day} hằng tháng (tháng thiếu ngày thì lấy ngày cuối tháng)` : `Ngày ${day} hằng tháng`;
}
