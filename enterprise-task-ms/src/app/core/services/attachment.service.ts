import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../constants/app.constants';
import { EntityId } from '../models/common-id.model';
import { Attachment, AttachmentPage } from '../models/attachment.model';

@Injectable({ providedIn: 'root' })
export class AttachmentService {
  private readonly http = inject(HttpClient);
  private url(task: EntityId) { return `${API_BASE_URL}/tasks/${encodeURIComponent(task)}/attachments`; }
  list(task: EntityId, page = 1) {
    return firstValueFrom(this.http.get<AttachmentPage>(this.url(task), { params: { page, pageSize: 25 } }));
  }
  upload(task: EntityId, file: File) {
    const form = new FormData(); form.append('file', file, file.name);
    // App uses Angular's XHR backend; real UploadProgress events pass through authInterceptor.
    return this.http.post<Attachment>(this.url(task), form, { observe: 'events', reportProgress: true });
  }
  download(task: EntityId, id: string) {
    return firstValueFrom(this.http.get(`${this.url(task)}/${id}/download`, { responseType: 'blob' }));
  }
  delete(task: EntityId, id: string) { return firstValueFrom(this.http.delete<void>(`${this.url(task)}/${id}`)); }
}
