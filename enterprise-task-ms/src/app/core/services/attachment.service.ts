import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom, lastValueFrom } from 'rxjs';
import { API_BASE_URL } from '../constants/app.constants';
import { EntityId } from '../models/common-id.model';
import { Attachment, AttachmentOwnerKind, AttachmentPage } from '../models/attachment.model';

@Injectable({ providedIn: 'root' })
export class AttachmentService {
  private readonly http = inject(HttpClient);
  private url(owner: EntityId, kind: AttachmentOwnerKind) { return `${API_BASE_URL}/${kind}/${encodeURIComponent(owner)}/attachments`; }
  list(owner: EntityId, page = 1, kind: AttachmentOwnerKind = 'tasks') {
    return firstValueFrom(this.http.get<AttachmentPage>(this.url(owner, kind), { params: { page, pageSize: 25 } }));
  }
  upload(owner: EntityId, file: File, kind: AttachmentOwnerKind = 'tasks') {
    const form = new FormData(); form.append('file', file, file.name);
    // App uses Angular's XHR backend; real UploadProgress events pass through authInterceptor.
    return this.http.post<Attachment>(this.url(owner, kind), form, { observe: 'events', reportProgress: true });
  }
  download(owner: EntityId, id: string, kind: AttachmentOwnerKind = 'tasks') {
    return firstValueFrom(this.http.get(`${this.url(owner, kind)}/${id}/download`, { responseType: 'blob' }));
  }
  delete(owner: EntityId, id: string, kind: AttachmentOwnerKind = 'tasks') { return firstValueFrom(this.http.delete<void>(`${this.url(owner, kind)}/${id}`)); }

  /** One after another. Answers the names of the files that did not arrive; the others are saved. */
  async uploadAll(owner: EntityId, files: File[], kind: AttachmentOwnerKind = 'tasks') {
    const failed: string[] = [];
    for (const file of files) {
      try { await lastValueFrom(this.upload(owner, file, kind)); } catch { failed.push(file.name); }
    }
    return failed;
  }
}
