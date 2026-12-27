import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL } from '../constants/app.constants';
import { TaskReport, TaskReportQuery } from '../models/report.model';

@Injectable({ providedIn: 'root' })
export class ReportService {
  private readonly http = inject(HttpClient);

  getTaskReport(query: TaskReportQuery): Promise<TaskReport> {
    return firstValueFrom(this.http.get<TaskReport>(`${API_BASE_URL}/reports/tasks`, { params: this.params(query) }));
  }
  exportTaskReport(query: TaskReportQuery): Promise<Blob> {
    return firstValueFrom(this.http.get(`${API_BASE_URL}/reports/tasks/export`, { params: this.params(query), responseType: 'blob' }));
  }

  private params(query: TaskReportQuery) {
    const params = new HttpParams().set('from', query.from).set('to', query.to);
    return query.departmentId ? params.set('departmentId', query.departmentId) : params;
  }
}