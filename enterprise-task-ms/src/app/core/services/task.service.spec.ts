import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { Task } from '../models/task.model';
import { AuthService } from './auth.service';
import { TaskApiClient } from './task-api.client';
import { TaskStateStore } from './task-state.store';
import { TaskService } from './task.service';

const id = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa';
const user = '22222222-2222-2222-2222-222222222222';
const original: Task = { id, code: 'CV-1', title: 'Nội dung cũ', statusId: 1, progress: 0,
  assigneeId: user, attachmentNames: ['Tệp cũ.pdf'], processingNotes: ['Ghi chú cũ'], createdAt: new Date(2026, 9, 1) };
const options = { taskTypes: [], departments: [], users: [], priorities: [], urgencyLevels: [], securityLevels: [], sources: [] };
function deferred() {
  let resolve!: () => void;
  const promise = new Promise<void>(done => { resolve = done; });
  return { promise, resolve };
}

describe('TaskService persistent edit', () => {
  let service: TaskService;
  const api = { loadSnapshot: vi.fn(), updateTask: vi.fn(), getTask: vi.fn(),
    createTask: vi.fn(), duplicateTask: vi.fn(), archiveTask: vi.fn(), updateStatus: vi.fn(), updateSubtask: vi.fn(), setProgressMode: vi.fn(), getActivities: vi.fn() };
  beforeEach(async () => {
    vi.resetAllMocks();
    api.loadSnapshot.mockResolvedValue({ tasks: [{ ...original }], activities: [], formOptions: options });
    api.updateTask.mockResolvedValue(undefined);
    api.getTask.mockResolvedValue({ ...original, title: 'Tên từ máy chủ' });
    api.getActivities.mockResolvedValue([]);
    TestBed.configureTestingModule({ providers: [
      TaskService, { provide: TaskApiClient, useValue: api },
      { provide: AuthService, useValue: { canEditTask: () => true } },
      { provide: TaskStateStore, useValue: { tasks: signal<Task[]>([]), activities: signal([]), formOptions: signal(options) } }
    ] });
    service = TestBed.inject(TaskService);
    await service.loadFromApi();
  });

  it('waits for PUT, sends DateOnly/null fields, then uses canonical server detail', async () => {
    const pending = deferred();
    api.updateTask.mockReturnValue(pending.promise);
    const result = service.updateTask({ ...original, title: '  Tên mới  ', startDate: new Date(2026, 9, 21) });
    expect(service.getById(id)?.title).toBe('Nội dung cũ');
    expect(api.getTask).not.toHaveBeenCalled();
    expect(api.updateTask).toHaveBeenCalledWith(id, expect.objectContaining({
      title: 'Tên mới', startDate: '2026-10-21', dueDate: null, description: null,
      projectId: null, parentTaskId: null, statusId: 1, collaboratorIds: [], watcherIds: [], tags: []
    }));
    expect(api.updateTask.mock.calls[0][1]).not.toHaveProperty('attachmentNames');
    pending.resolve();
    expect((await result).success).toBe(true);
    expect(service.getById(id)?.title).toBe('Tên từ máy chủ');
  });

  it('keeps committed state and reports a Vietnamese error when PUT is forbidden', async () => {
    api.updateTask.mockRejectedValue(new HttpErrorResponse({ status: 403 }));
    const result = await service.updateTask({ ...original, title: 'Bản nháp' });
    expect(result.success).toBe(false);
    expect(result.message).toBe('Bạn không có quyền lưu thay đổi này.');
    expect(service.getById(id)?.title).toBe('Nội dung cũ');
    expect(service.activities()).toEqual([]);
    expect(api.getTask).not.toHaveBeenCalled();
  });

  it('does not misreport a confirmed save as failed when refresh fails', async () => {
    api.getTask.mockRejectedValue(new HttpErrorResponse({ status: 404 }));
    const result = await service.updateTask({ ...original, title: 'Đã lưu', attachmentNames: ['Không gửi'], processingNotes: ['Không gửi'] });
    expect(result.success).toBe(true);
    expect(result.message).toContain('Đã lưu thay đổi');
    expect(service.getById(id)?.title).toBe('Đã lưu');
    expect(service.getById(id)?.attachmentNames).toEqual(['Tệp cũ.pdf']);
    expect(service.getById(id)?.processingNotes).toEqual(['Ghi chú cũ']);
  });

  it('prevents a duplicate submission for the same task', async () => {
    const pending = deferred(); api.updateTask.mockReturnValue(pending.promise);
    const first = service.updateTask({ ...original, title: 'Tên mới' });
    expect((await service.updateTask({ ...original, title: 'Gửi lặp' })).success).toBe(false);
    expect(api.updateTask).toHaveBeenCalledTimes(1);
    pending.resolve(); await first;
  });

  it('rejects numeric mock IDs instead of pretending to persist them', async () => {
    service.tasks.set([{ ...original, id: 1 }]);
    const result = await service.updateTask({ ...original, id: 1 });
    expect(result.success).toBe(false);
    expect(result.message).toContain('Dữ liệu mẫu');
    expect(api.updateTask).not.toHaveBeenCalled();
  });

  it('does not submit missing required edit values', async () => {
    expect((await service.updateTask({ ...original, title: '   ' })).success).toBe(false);
    expect((await service.updateTask({ ...original, statusId: undefined })).success).toBe(false);
    expect(api.updateTask).not.toHaveBeenCalled();
  });

  it('creates only after acknowledgement and uses the server UUID', async () => {
    const pending = new Promise<{id:string}>(resolve => setTimeout(() => resolve({id}), 10));
    api.createTask.mockReturnValue(pending);
    const result = service.createTask({ title: 'Tạo mới', watcherIds: [], attachmentNames: [], tags: [] });
    expect(service.tasks()).toHaveLength(1);
    expect((await result).success).toBe(true);
    expect(service.tasks()).toHaveLength(1); // Same receipt ID upserts, no fake numeric row.
    expect(service.getById(id)?.title).toBe('Tên từ máy chủ');
  });

  it('keeps a task visible when archive is denied, removes only after success', async () => {
    api.archiveTask.mockRejectedValue(new HttpErrorResponse({ status: 403 }));
    expect((await service.archiveTask(id)).success).toBe(false);
    expect(service.getById(id)).not.toBeNull();
    api.archiveTask.mockResolvedValue(undefined);
    expect((await service.archiveTask(id)).success).toBe(true);
    expect(service.getById(id)).toBeNull();
    expect(api.getTask).not.toHaveBeenCalled();
  });

  it('duplicates with file copying explicitly disabled and reads the returned task', async () => {
    const copiedId='bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb';
    api.duplicateTask.mockResolvedValue({id:copiedId});api.getTask.mockResolvedValue({...original,id:copiedId});
    expect((await service.duplicateTask(id)).success).toBe(true);
    expect(api.duplicateTask).toHaveBeenCalledWith(id,{resetPeople:false,resetAttachments:true});
    expect(api.getTask).toHaveBeenCalledWith(copiedId);
    expect(service.tasks()).toHaveLength(2);
  });

  it('does not change status or report success if the server rejects a drag/action', async () => {
    api.updateStatus.mockRejectedValue(new HttpErrorResponse({status:409}));
    expect((await service.changeStatus(id,2)).success).toBe(false);
    expect(service.getById(id)?.statusId).toBe(1);
    expect(service.mutationError()).toContain('xung đột');
  });

  it('clears subtask fields explicitly and refreshes parent progress/suggestion from the server', async () => {
    api.updateSubtask.mockResolvedValue(undefined);
    api.getTask.mockResolvedValue({ ...original,progress:75,parentCompletionSuggested:false });
    const result=await service.updateSubtask(id,'child',{assigneeId:undefined,dueDate:undefined});
    expect(api.updateSubtask).toHaveBeenCalledWith(id,'child',expect.objectContaining({clearAssignee:true,clearDueDate:true}));
    expect(result.task?.progress).toBe(75);expect(service.getById(id)?.progress).toBe(75);
    expect(api.getActivities).toHaveBeenCalledWith(id);
  });

  it('switches progress mode with the latest revision and preserves state on rejection', async () => {
    service.tasks.set([{...original,revision:9,subtaskProgressAutoSync:true}]);
    api.setProgressMode.mockRejectedValue(new HttpErrorResponse({status:409}));
    expect((await service.setProgressMode(id,false)).success).toBe(false);
    expect(api.setProgressMode).toHaveBeenCalledWith(id,{autoSync:false,expectedRevision:9});
    expect(service.getById(id)?.subtaskProgressAutoSync).toBe(true);
  });
});
