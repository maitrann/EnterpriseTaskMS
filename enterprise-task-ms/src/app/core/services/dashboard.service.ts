import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL } from '../constants/app.constants';
import { DashboardSummary } from '../models/dashboard.model';
import { TaskAtRisk } from '../models/task-suggestion.model';

@Injectable({ providedIn: 'root' })
export class DashboardService {
  private readonly http = inject(HttpClient);

  getSummary() {
    return firstValueFrom(this.http.get<DashboardSummary>(`${API_BASE_URL}/dashboard/summary`));
  }

  getAtRisk() {
    return firstValueFrom(this.http.get<TaskAtRisk[]>(`${API_BASE_URL}/tasks/risks`));
  }
}