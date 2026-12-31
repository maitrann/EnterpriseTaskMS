import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse, HttpEvent, HttpEventType, HttpResponse } from '@angular/common/http';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { Subject } from 'rxjs';
import { TaskAttachmentsComponent } from './task-attachments.component';
import { AttachmentService } from '../../../../core/services/attachment.service';
import { Attachment, AttachmentPage } from '../../../../core/models/attachment.model';

const row: Attachment = { id: 'file-a', taskId: 'task-a', fileName: '<img src=x onerror=alert(1)>.txt', fileSize: 100,
  contentType: 'text/plain', uploadedBy: 'actor', uploaderName: 'Nguyễn An', createdAt: '2026-11-07T08:00:00Z', status: 'available', canDownload: true, canDelete: true };
const page: AttachmentPage = { items: [row], total: 1, page: 1, pageSize: 25, canUpload: true, canDelete: true, maxBytes: 10485760, allowedExtensions: ['.pdf', '.txt'] };

describe('Secure task attachments', () => {
  const api = { list: vi.fn(), upload: vi.fn(), download: vi.fn(), delete: vi.fn() };
  let events: Subject<HttpEvent<Attachment>>;
  beforeEach(() => {
    vi.resetAllMocks(); events = new Subject(); api.list.mockResolvedValue(page); api.upload.mockReturnValue(events);
    TestBed.configureTestingModule({ imports: [TaskAttachmentsComponent], providers: [{ provide: AttachmentService, useValue: api }] });
  });
  async function setup() {
    const f = TestBed.createComponent(TaskAttachmentsComponent); f.componentRef.setInput('taskId', 'task-a');
    f.detectChanges(); await f.whenStable(); f.detectChanges(); return f;
  }
  function choose(c: TaskAttachmentsComponent, file: File) { c.choose({ target: { files: [file], value: 'chosen' } } as unknown as Event); }
  it('renders filenames as text, shows canonical metadata and requires delete confirmation', async () => {
    const f = await setup(); const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('.file-name')?.textContent).toBe(row.fileName); expect(el.querySelector('img,script')).toBeNull();
    expect(el.textContent).toContain('Nguyễn An'); expect(el.textContent).toContain('07/11/2026');
    const c = f.componentInstance; await c.confirmDelete(); expect(api.delete).not.toHaveBeenCalled();
    c.pendingDelete.set(row); api.delete.mockResolvedValue(undefined); await c.confirmDelete();
    expect(api.delete).toHaveBeenCalledWith('task-a', 'file-a', 'tasks'); expect(c.notice()).toBe('Đã xóa tệp.');
  });
  it('rejects oversize/unsupported/empty files locally without sending bytes', async () => {
    const c = (await setup()).componentInstance;
    choose(c, new File(['exe'], 'x.exe')); expect(c.error()).toContain('không được hỗ trợ'); expect(c.file()).toBeNull();
    const large = new File(['x'], 'x.txt'); Object.defineProperty(large, 'size', { value: 10485761 });
    choose(c, large); expect(c.error()).toContain('vượt quá'); choose(c, new File([], 'empty.txt')); expect(c.file()).toBeNull();
    c.upload(); expect(api.upload).not.toHaveBeenCalled();
  });
  it('displays actual progress and clears selection only after confirmed response', async () => {
    const f = await setup(); const c = f.componentInstance; choose(c, new File(['xin chào'], 'tệp.txt', { type: 'text/plain' }));
    c.upload(); c.upload(); expect(api.upload).toHaveBeenCalledTimes(1);
    events.next({ type: HttpEventType.UploadProgress, loaded: 40, total: 100 }); f.detectChanges();
    expect(f.nativeElement.querySelector('progress').value).toBe(40); expect(c.file()).not.toBeNull();
    events.next({ type: HttpEventType.UploadProgress, loaded: 100, total: 100 }); f.detectChanges();
    expect(f.nativeElement.textContent).toContain('Đang xác nhận lưu tệp');
    events.next(new HttpResponse({ status: 201, body: row })); await f.whenStable();
    expect(c.uploading()).toBe(false); expect(c.file()).toBeNull(); expect(c.notice()).toBe('Đã tải tệp lên.');
  });
  it('retains selection and exposes denied/storage errors without automatic retry', async () => {
    const c = (await setup()).componentInstance; choose(c, new File(['abc'], 'x.txt')); c.upload();
    events.error(new HttpErrorResponse({ status: 403 })); expect(c.error()).toContain('không có quyền'); expect(c.file()).not.toBeNull();
    expect(api.upload).toHaveBeenCalledTimes(1);
    api.download.mockRejectedValue(new HttpErrorResponse({ status: 503 })); await c.download(row);
    expect(c.error()).toContain('Chưa hoàn tất');
  });
  it('hides mutation controls for read-only actors and ignores stale responses on task changes', async () => {
    const f = await setup(); const c = f.componentInstance; let resolve!: (value: AttachmentPage) => void;
    api.list.mockReturnValueOnce(new Promise(r => resolve = r)); const old = c.load(2);
    api.list.mockResolvedValueOnce({ ...page, items: [], canUpload: false, canDelete: false });
    f.componentRef.setInput('taskId', 'task-b'); f.detectChanges(); await f.whenStable(); resolve({ ...page, page: 2 }); await old; f.detectChanges();
    expect(c.page()?.page).toBe(1); expect(f.nativeElement.querySelector('input[type=file]')).toBeNull();
    c.file.set(new File(['x'], 'x.txt')); c.upload(); expect(api.upload).not.toHaveBeenCalled();
  });
  it('cancels upload subscriptions when leaving the task and preserves confirmed success on refresh failure', async () => {
    const f = await setup(); const c = f.componentInstance; choose(c, new File(['abc'], 'x.txt')); c.upload();
    api.list.mockRejectedValueOnce(new Error('offline')); events.next(new HttpResponse({ status: 201, body: row }));
    await f.whenStable(); expect(c.notice()).toBe('Đã tải tệp lên.'); expect(c.error()).toContain('Không tải được');
    expect(api.upload).toHaveBeenCalledTimes(1); f.destroy(); expect(events.observed).toBe(false);
  });
});
