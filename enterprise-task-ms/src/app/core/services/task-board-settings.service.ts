import { HttpClient, HttpContext, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL } from '../constants/app.constants';
import { BACKGROUND_REQUEST } from '../interceptors/loading.interceptor';

/** Address parameters of the task page, without paging. */
export type TaskFilters = Record<string, string>;
export interface SavedTaskView { id: string; name: string; filters: TaskFilters; }
export interface ColumnLimit { statusId: number; maxTasks: number; current: number; }
export interface ColumnLimits { canEdit: boolean; limits: ColumnLimit[]; }

/** Same list as SaveTaskViewRequest on the server. */
export const SAVED_FILTER_KEYS = ['view', 'search', 'priorityId', 'departmentId', 'projectId', 'assigneeId', 'tag', 'due', 'dueFrom', 'dueTo', 'sort', 'direction'] as const;

export const sameFilters = (first: TaskFilters, second: TaskFilters) =>
  SAVED_FILTER_KEYS.every((key) => (first[key] ?? '') === (second[key] ?? ''));

@Injectable({ providedIn: 'root' })
export class TaskBoardSettingsService {
  private readonly http = inject(HttpClient);
  private readonly url = `${API_BASE_URL}/task-board`;

  getViews() { return firstValueFrom(this.http.get<SavedTaskView[]>(`${this.url}/views`)); }
  saveView(name: string, filters: TaskFilters) { return firstValueFrom(this.http.post<SavedTaskView>(`${this.url}/views`, { name, filters })); }
  deleteView(id: string) { return firstValueFrom(this.http.delete<void>(`${this.url}/views/${id}`)); }

  /** Read next to the board itself, so it does not move the loading bar. */
  getLimits(departmentId: number) {
    return firstValueFrom(this.http.get<ColumnLimits>(`${this.url}/limits`, {
      params: new HttpParams().set('departmentId', departmentId), context: new HttpContext().set(BACKGROUND_REQUEST, true)
    }));
  }
  setLimit(departmentId: number, statusId: number, maxTasks: number | null) {
    return firstValueFrom(this.http.put<void>(`${this.url}/limits`, { departmentId, statusId, maxTasks }));
  }
}
