import { CommonModule } from '@angular/common';
import { Component, EventEmitter, Input, OnDestroy, Output, inject, signal } from '@angular/core';
import { HttpErrorResponse, HttpEventType } from '@angular/common/http';
import { Subscription } from 'rxjs';
import { Attachment, AttachmentOwnerKind, AttachmentPage } from '../../../../core/models/attachment.model';
import { EntityId } from '../../../../core/models/common-id.model';
import { AttachmentService } from '../../../../core/services/attachment.service';

@Component({
  selector: 'app-task-attachments', standalone: true, imports: [CommonModule],
  templateUrl: './task-attachments.component.html', styleUrl: './task-attachments.component.scss'
})
export class TaskAttachmentsComponent implements OnDestroy {
  private readonly api = inject(AttachmentService);
  private id: EntityId | null = null;
  private version = 0;
  private uploadSubscription?: Subscription;
  private destroyed = false;
  /** Set as a plain attribute, so that it is known before the first list is read. */
  @Input() kind: AttachmentOwnerKind = 'tasks';
  private state: unknown;
  /** Reads the list again when it changes: what may be done with the files can depend on it. */
  @Input() set ownerState(value: unknown) {
    const again = this.state !== undefined && this.state !== value;
    this.state = value;
    if (again) void this.load();
  }
  @Input({ required: true }) set taskId(id: EntityId) {
    if (id === this.id) return;
    this.uploadSubscription?.unsubscribe(); this.id = id; this.version++;
    this.page.set(null); this.file.set(null); this.uploading.set(false); this.progress.set(null);
    this.pendingDelete.set(null); this.busyId.set(null); this.error.set(''); this.notice.set('');
    void this.load(1);
  }
  @Output() changed = new EventEmitter<void>();
  readonly page = signal<AttachmentPage | null>(null);
  readonly loading = signal(false);
  readonly file = signal<File | null>(null);
  readonly uploading = signal(false);
  readonly progress = signal<number | null>(null);
  readonly error = signal('');
  readonly notice = signal('');
  readonly pendingDelete = signal<Attachment | null>(null);
  readonly busyId = signal<string | null>(null);
  async load(page = this.page()?.page ?? 1) {
    const id = this.id; if (id == null) return;
    const version = ++this.version; this.loading.set(true); this.error.set('');
    try {
      const result = await this.api.list(id, page, this.kind);
      if (id === this.id && version === this.version && !this.destroyed) this.page.set(result);
    } catch {
      if (id === this.id && version === this.version && !this.destroyed) {
        this.page.set(null); this.error.set('Không tải được danh sách tệp. Vui lòng thử lại.');
      }
    } finally { if (id === this.id && version === this.version && !this.destroyed) this.loading.set(false); }
  }
  readonly dragOver = signal(false);
  onDrop(event: DragEvent) {
    event.preventDefault(); this.dragOver.set(false);
    if (this.page()?.canUpload && !this.uploading()) this.accept(event.dataTransfer?.files[0] ?? null);
  }
  icon(name: string) {
    const extension = name.split('.').pop()?.toLowerCase() ?? '';
    return extension === 'pdf' ? 'pi-file-pdf' : ['png', 'jpg', 'jpeg'].includes(extension) ? 'pi-image' : 'pi-file';
  }
  choose(event: Event) {
    const input = event.target as HTMLInputElement; const selected = input.files?.[0] ?? null; input.value = '';
    this.accept(selected);
  }
  private accept(selected: File | null) {
    this.file.set(null); this.error.set(''); this.notice.set('');
    if (!selected) return;
    if (!selected.size || selected.size > (this.page()?.maxBytes ?? 0)) { this.error.set('Tệp rỗng hoặc vượt quá dung lượng cho phép.'); return; }
    const ext = '.' + selected.name.split('.').pop()?.toLowerCase();
    if (!this.page()?.allowedExtensions.includes(ext)) { this.error.set('Loại tệp không được hỗ trợ. Chọn PDF, PNG, JPEG hoặc TXT.'); return; }
    this.file.set(selected);
  }
  upload() {
    const id = this.id; const file = this.file();
    if (id == null || !file || this.uploading() || !this.page()?.canUpload) return;
    this.uploading.set(true); this.progress.set(null); this.error.set(''); this.notice.set('');
    this.uploadSubscription = this.api.upload(id, file, this.kind).subscribe({
      next: event => {
        if (id !== this.id || this.destroyed) return;
        if (event.type === HttpEventType.UploadProgress) this.progress.set(event.total ? Math.min(100, Math.round(event.loaded * 100 / event.total)) : null);
        if (event.type === HttpEventType.Response) {
          this.uploading.set(false); this.file.set(null); this.notice.set('Đã tải tệp lên.');
          this.changed.emit(); void this.load(1);
        }
      },
      error: error => {
        if (id !== this.id || this.destroyed) return;
        this.uploading.set(false); this.error.set(this.message(error));
        // Refresh capabilities/state after ambiguous failures, never automatically resend bytes.
      }
    });
  }
  async download(row: Attachment) {
    const id = this.id; if (id == null || this.busyId() || !row.canDownload) return;
    this.busyId.set(row.id); this.error.set('');
    try {
      const blob = await this.api.download(id, row.id, this.kind); if (id !== this.id || this.destroyed) return;
      const url = URL.createObjectURL(blob); const link = document.createElement('a');
      link.href = url; link.download = row.fileName; link.click(); setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) { if (id === this.id && !this.destroyed) this.error.set(this.message(error)); }
    finally { if (id === this.id && !this.destroyed) this.busyId.set(null); }
  }
  async confirmDelete() {
    const id = this.id; const row = this.pendingDelete();
    if (id == null || !row || this.busyId() || !row.canDelete) return;
    this.busyId.set(row.id); this.error.set(''); this.notice.set('');
    try {
      await this.api.delete(id, row.id, this.kind); if (id !== this.id || this.destroyed) return;
      this.pendingDelete.set(null); this.notice.set('Đã xóa tệp.'); this.changed.emit();
      await this.load(1);
    } catch (error) {
      if (id === this.id && !this.destroyed) {
        this.pendingDelete.set(null); await this.load(); this.error.set(this.message(error));
      }
    } finally { if (id === this.id && !this.destroyed) this.busyId.set(null); }
  }
  size(bytes: number) { return bytes < 1024 ? `${bytes} B` : bytes < 1048576 ? `${this.decimal(bytes / 1024)} KB` : `${this.decimal(bytes / 1048576)} MiB`; }
  private decimal(value: number) { return new Intl.NumberFormat('vi-VN', { minimumFractionDigits: 1, maximumFractionDigits: 1 }).format(value); }
  private message(error: unknown) {
    const status = error instanceof HttpErrorResponse ? error.status : 0;
    return status === 403 ? 'Bạn không có quyền thực hiện thao tác với tệp.'
      : status === 404 ? 'Tệp không còn khả dụng với tài khoản của bạn.'
      : status === 400 || status === 413 ? 'Tệp rỗng, quá lớn hoặc dữ liệu không hợp lệ.'
      : status === 415 ? 'Loại hoặc nội dung tệp không hợp lệ.'
      : status === 409 ? 'Tệp đã đổi trạng thái. Vui lòng tải lại danh sách.'
      : 'Chưa hoàn tất thao tác với tệp. Hãy tải lại danh sách trước khi thử lại.';
  }
  ngOnDestroy() { this.destroyed = true; this.version++; this.uploadSubscription?.unsubscribe(); }
}
