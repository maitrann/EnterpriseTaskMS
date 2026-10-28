import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AuthService } from '../../../../core/services/auth.service';
import { TaskService } from '../../../../core/services/task.service';
import { ProjectService } from '../../../../core/services/project.service';
import { Task } from '../../../../core/models/task.model';
import { TaskActionResult } from '../../../../core/services/task.service';
import { TaskBoardComponent } from './task-board.component';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { BehaviorSubject } from 'rxjs';

const task: Task = { id: 'id', code: 'CV', title: 'Bản nháp', progress: 0, createdAt: new Date() };
describe('TaskBoard edit lifecycle', () => {
  let board: TaskBoardComponent;
  const updateTask = vi.fn();
  const navigate = vi.fn();
  const getPage = vi.fn();
  let params: BehaviorSubject<ReturnType<typeof convertToParamMap>>;
  beforeEach(() => {
    vi.resetAllMocks();
    params = new BehaviorSubject(convertToParamMap({}));
    getPage.mockResolvedValue({ items: [task], total: 61, page: 1, pageSize: 25 });
    TestBed.configureTestingModule({ imports: [TaskBoardComponent], providers: [
      { provide: TaskService, useValue: { tasks: signal([task]), formOptions: signal({}), updateTask, listRevision: signal(0), getPage, cachePage: vi.fn() } },
      { provide: ActivatedRoute, useValue: { queryParamMap: params } },
      { provide: Router, useValue: { navigate } },
      { provide: AuthService, useValue: { hasSpecialTaskPermission: () => false } },
      { provide: ProjectService, useValue: { getProjectOptions: () => [] } }
    ] }).overrideComponent(TaskBoardComponent, { set: { template: '', imports: [] } });
    board = TestBed.createComponent(TaskBoardComponent).componentInstance;
    board.editingTask.set(task);
  });

  it('restores URL query, forwards server filters and writes paging/filter changes to the URL', async () => {
    params.next(convertToParamMap({ page: '2', pageSize: '10', search: 'Có dấu', view: 'all', sort: 'dueDate', direction: 'asc' }));
    TestBed.tick(); await Promise.resolve();
    expect(getPage).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2, pageSize: 10, search: 'Có dấu', statusIds: [], sort: 'dueDate', direction: 'asc' }));
    expect(board.total()).toBe(61);
    board.onPriorityChange(3);
    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { page: 1, priorityId: 3 }, queryParamsHandling: 'merge' }));
    board.changePage(1);
    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { page: 3 } }));
  });

  it('ignores late results and clears rows on the current request failure', async () => {
    let resolve!: (v: unknown) => void;
    getPage.mockReturnValueOnce(new Promise(r => resolve = r));
    const first = board.loadPage();
    getPage.mockRejectedValueOnce(new Error('offline'));
    await board.loadPage();
    resolve({ items: [task], total: 99 }); await first;
    expect(board.tasks()).toEqual([]); expect(board.total()).toBe(0);
    expect(board.listError()).toContain('Không thể tải'); expect(board.loading()).toBe(false);
  });

  it('keeps draft/modal on failure and exposes the Vietnamese error', async () => {
    updateTask.mockResolvedValue({ success: false, message: 'Không có quyền lưu.' });
    await board.saveTask(task);
    expect(board.editingTask()).toBe(task);
    expect(board.editError()).toBe('Không có quyền lưu.');
    expect(board.savingEdit()).toBe(false);
  });

  it('blocks close/repeated submission while saving then refreshes selected detail', async () => {
    let complete!: (value: TaskActionResult) => void;
    updateTask.mockReturnValue(new Promise<TaskActionResult>(resolve => { complete = resolve; }));
    board.selectedTask.set(task);
    const first = board.saveTask(task);
    board.closeEditModal(); await board.saveTask(task);
    expect(board.editingTask()).toBe(task); expect(updateTask).toHaveBeenCalledTimes(1);
    const saved = { ...task, title: 'Đã lưu' };
    complete({ success: true, task: saved }); await first;
    expect(board.editingTask()).toBeNull(); expect(board.selectedTask()).toEqual(saved);
    expect(board.transitionMessage()).toBe('Đã lưu thay đổi.');
  });
});
