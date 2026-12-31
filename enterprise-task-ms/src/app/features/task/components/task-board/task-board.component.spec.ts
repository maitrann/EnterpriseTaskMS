import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AttachmentService } from '../../../../core/services/attachment.service';
import { TaskService } from '../../../../core/services/task.service';
import { ProjectService } from '../../../../core/services/project.service';
import { Task } from '../../../../core/models/task.model';
import { TaskActionResult } from '../../../../core/services/task.service';
import { TaskBoardSettingsService } from '../../../../core/services/task-board-settings.service';
import { TaskTemplateService } from '../../../../core/services/task-template.service';
import { TaskBoardComponent } from './task-board.component';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { BehaviorSubject, Subject } from 'rxjs';
import { RealtimeNotificationService } from '../../../../core/services/realtime-notification.service';

const task: Task = { id: 'id', code: 'CV', title: 'Bản nháp', progress: 0, createdAt: new Date() };
const uploadAll = vi.fn();

describe('TaskBoard edit lifecycle', () => {
  let board: TaskBoardComponent;
  const updateTask = vi.fn();
  const navigate = vi.fn();
  const getPage = vi.fn();
  const settings = { getLimits: vi.fn(), setLimit: vi.fn() };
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
      { provide: TaskBoardSettingsService, useValue: settings },
      { provide: TaskTemplateService, useValue: { list: vi.fn().mockResolvedValue([]) } },
      { provide: AttachmentService, useValue: { uploadAll } },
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

  it('reads the limits of the chosen department again after each refresh, and swaps filters for a view', async () => {
    settings.getLimits.mockResolvedValue({ canEdit: true, limits: [{ statusId: 3, maxTasks: 2, current: 3 }] });
    TestBed.tick(); await vi.waitFor(() => expect(board.loading()).toBe(false));
    expect(settings.getLimits).not.toHaveBeenCalled();
    params.next(convertToParamMap({ departmentId: '4', due: 'overdue', page: '2', taskId: undefined }));
    TestBed.tick(); await vi.waitFor(() => expect(board.limitOf(3)?.current).toBe(3));
    expect(board.filters()).toEqual({ departmentId: '4', due: 'overdue' });
    expect(getPage).toHaveBeenLastCalledWith(expect.objectContaining({ due: 'overdue', departmentId: 4 }));
    const before = settings.getLimits.mock.calls.length;
    await board.loadPage();
    expect(settings.getLimits.mock.calls.length).toBe(before + 1);
    board.applyView({ tag: 'Nội dung' });
    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { tag: 'Nội dung' } }));
    settings.setLimit.mockRejectedValueOnce(new Error('offline'));
    await board.saveLimit(3, 5);
    expect([board.transitionOk(), board.transitionMessage()]).toEqual([false, 'Chưa lưu được giới hạn của cột. Vui lòng thử lại.']);
  });

  it('moves a card into a full column, and says so', async () => {
    settings.getLimits.mockResolvedValue({ canEdit: true, limits: [{ statusId: 3, maxTasks: 2, current: 2 }] });
    params.next(convertToParamMap({ departmentId: '4' }));
    TestBed.tick(); await vi.waitFor(() => expect(board.limitOf(3)).toBeDefined());
    const changeStatus = vi.fn().mockResolvedValue({ success: true, message: 'Đã chuyển.' });
    Object.assign(TestBed.inject(TaskService), { changeStatus });
    const drop = (departmentId: number) => board.drop({ previousContainer: { data: [{ ...task, departmentId, statusId: 2, canUpdate: true }] }, container: { data: [] }, previousIndex: 0, currentIndex: 0 } as never, 3);
    await drop(4);
    expect(changeStatus).toHaveBeenCalledWith('id', 3);
    expect(board.transitionMessage()).toContain('vượt giới hạn 2 việc');
    await drop(5); // someone else's department has its own limits
    expect(board.transitionMessage()).toBe('Đã chuyển.');
  });

  it('moves a deadline at once, offers to undo it, and puts it back when refused', async () => {
    TestBed.tick(); await vi.waitFor(() => expect(board.loading()).toBe(false));
    const moved = { ...task, dueDate: new Date(2027, 0, 5), startDate: new Date(2027, 0, 2), revision: 3 };
    const setDueDate = vi.fn().mockResolvedValue({ success: true, task: { ...moved, dueDate: new Date(2027, 0, 8), revision: 4 } });
    Object.assign(TestBed.inject(TaskService), { setDueDate });
    board.tasks.set([moved]);
    const shown = () => board.tasks()[0].dueDate!.getDate();

    await board.moveDeadline(moved, '2027-01-01');
    expect(setDueDate).not.toHaveBeenCalled();
    expect(board.transitionMessage()).toContain('bắt đầu ngày 02/01/2027');
    const saving = board.moveDeadline(moved, '2027-01-08');
    expect(shown()).toBe(8);
    await saving;
    expect(setDueDate).toHaveBeenCalledWith('id', '2027-01-08', 3);
    expect(board.lastMove()).toMatchObject({ day: '2027-01-05', task: { revision: 4 } });
    await board.moveDeadline(board.lastMove()!.task, '2027-01-05', false);
    expect(setDueDate).toHaveBeenLastCalledWith('id', '2027-01-05', 4);
    expect([shown(), board.lastMove()]).toEqual([5, null]);
    setDueDate.mockResolvedValue({ success: false, message: 'Bị từ chối' });
    await board.moveDeadline(moved, '2027-01-09');
    expect([shown(), board.transitionMessage(), board.transitionOk()]).toEqual([5, 'Bị từ chối', false]);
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

  it('says which files did not arrive without presenting the saved task as a failure', async () => {
    const board = TestBed.createComponent(TaskBoardComponent).componentInstance;
    const createTask = vi.fn().mockResolvedValue({ success: true, task: { id: 'new' } });
    Object.assign(TestBed.inject(TaskService), { createTask });
    const input = { title: 'Có tệp', watcherIds: [], tags: [], files: [new File(['a'], 'a.pdf'), new File(['b'], 'b.pdf')] };
    uploadAll.mockResolvedValueOnce(['b.pdf']); await board.createTask(input);
    expect(uploadAll).toHaveBeenCalledWith('new', input.files); expect(board.isCreateModalOpen()).toBe(false); expect(board.createError()).toBe('');
    expect(board.transitionMessage()).toContain('Đã tạo công việc, nhưng chưa tải lên được b.pdf'); expect(board.transitionOk()).toBe(false);
    uploadAll.mockResolvedValueOnce([]); await board.createTask(input); expect(board.transitionOk()).toBe(true);
  });
});
