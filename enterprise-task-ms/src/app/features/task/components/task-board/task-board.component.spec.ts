import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { TaskService } from '../../../../core/services/task.service';
import { ProjectService } from '../../../../core/services/project.service';
import { Task } from '../../../../core/models/task.model';
import { TaskActionResult } from '../../../../core/services/task.service';
import { TaskBoardComponent } from './task-board.component';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { BehaviorSubject, Subject } from 'rxjs';
import { RealtimeNotificationService } from '../../../../core/services/realtime-notification.service';

const task: Task = { id: 'id', code: 'CV', title: 'Bản nháp', progress: 0, createdAt: new Date() };
describe('TaskBoard edit lifecycle', () => {
  let board: TaskBoardComponent;
  const updateTask = vi.fn();
  const navigate = vi.fn();
  const getPage = vi.fn();
  let tasksChanged$: Subject<void>;
  let params: BehaviorSubject<ReturnType<typeof convertToParamMap>>;
  beforeEach(() => {
    vi.resetAllMocks();
    tasksChanged$ = new Subject();
    params = new BehaviorSubject(convertToParamMap({}));
    getPage.mockResolvedValue({ items: [task], total: 61, page: 1, pageSize: 25 });
    TestBed.configureTestingModule({ imports: [TaskBoardComponent], providers: [
      { provide: TaskService, useValue: { tasks: signal([task]), formOptions: signal({}), updateTask, listRevision: signal(0), getPage, cachePage: vi.fn() } },
      { provide: ActivatedRoute, useValue: { queryParamMap: params } },
      { provide: Router, useValue: { navigate } },
      { provide: RealtimeNotificationService, useValue: { tasksChanged$ } },
      { provide: ProjectService, useValue: { getProjectOptions: () => [] } }
    ] }).overrideComponent(TaskBoardComponent, { set: { template: '', imports: [] } });
    board = TestBed.createComponent(TaskBoardComponent).componentInstance;
    board.editingTask.set(task);
  });

  it('restores URL query, forwards server filters and writes paging/filter changes to the URL', async () => {
    params.next(convertToParamMap({ page: '2', pageSize: '10', search: 'Có dấu', view: 'all', sort: 'dueDate', direction: 'asc' }));
    TestBed.tick(); await Promise.resolve();
    expect(getPage).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2, pageSize: 10, search: 'Có dấu', statusIds: [], sort: 'dueDate', direction: 'asc' }));
    await vi.waitFor(() => expect(board.total()).toBe(61));
    board.onPriorityChange(3);
    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { page: 1, priorityId: 3 }, queryParamsHandling: 'merge' }));
    board.changePage(1);
    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { page: 3 } }));
  });

  it('asks for the weeks of the month in calendar mode and gathers every page', async () => {
    getPage.mockImplementation(async (query: { page: number }) => ({ items: [{ ...task, id: 'p' + query.page }], total: 2, page: query.page, pageSize: 100 }));
    params.next(convertToParamMap({ mode: 'calendar', month: '2026-12', dueFrom: '2020-01-01' }));
    TestBed.tick(); await vi.waitFor(() => expect(board.tasks()).toHaveLength(2));
    expect(getPage).toHaveBeenCalledWith(expect.objectContaining({ page: 1, pageSize: 100, dueFrom: '2026-11-30', dueTo: '2027-01-03', sort: 'dueDate' }));
  });

  it('refreshes once in the background when others change tasks, and waits while a card is dragged', async () => {
    vi.useFakeTimers();
    try {
      TestBed.tick(); await vi.advanceTimersByTimeAsync(1000);
      const before = getPage.mock.calls.length;
      tasksChanged$.next(); tasksChanged$.next(); await vi.advanceTimersByTimeAsync(5000);
      expect(getPage.mock.calls.length).toBe(before + 1);
      expect(getPage).toHaveBeenLastCalledWith(expect.anything(), true);
      board.startDrag(); tasksChanged$.next(); await vi.advanceTimersByTimeAsync(5000);
      expect(getPage.mock.calls.length).toBe(before + 1);
      board.endDrag(); await vi.advanceTimersByTimeAsync(10);
      expect(getPage.mock.calls.length).toBe(before + 2);
      getPage.mockRejectedValueOnce(new Error('offline'));
      tasksChanged$.next(); await vi.advanceTimersByTimeAsync(2000);
      expect(board.tasks()).toHaveLength(1); expect(board.listError()).toBe('');
    } finally { vi.useRealTimers(); }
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
    expect(board.transitionOk()).toBe(true);
  });
});
