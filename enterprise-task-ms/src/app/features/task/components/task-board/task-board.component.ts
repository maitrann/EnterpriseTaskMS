import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TaskListQuery } from '../../../../core/models/list-page.model';
import { Component, computed, inject, signal, effect, DestroyRef, untracked } from '@angular/core';
import {
  CdkDragDrop,
  DragDropModule,
  moveItemInArray
} from '@angular/cdk/drag-drop';

import {
  canTransitionTaskStatus,
  getAllowedNextStatusIds,
  TASK_COMPLETED_STATUS_IDS,
  TASK_STATUS_IDS,
  TASK_STATUS_DEFINITIONS
} from '../../../../core/constants/task-status.constants';
import { CreateTaskInput, NO_TASK_PERMISSIONS } from '../../../../core/models/task-form.model';
import { Task } from '../../../../core/models/task.model';
import { auditTime } from 'rxjs';
import { isMonth, isoDay, monthDays } from '../../../../core/utils/calendar';
import { labelClass } from '../../../../core/utils/task-label';
import { getTaskDueState } from '../../../../core/utils/task-due';
import { ProjectService } from '../../../../core/services/project.service';
import { RealtimeNotificationService } from '../../../../core/services/realtime-notification.service';
import { AttachmentService } from '../../../../core/services/attachment.service';
import { TaskService } from '../../../../core/services/task.service';
import { TaskTemplate, TaskTemplateService } from '../../../../core/services/task-template.service';
import {
  CustomSelectComponent,
  CustomSelectOption
} from '../../../../shared/ui/custom-select/custom-select.component';
import { ColumnLimitComponent } from '../column-limit/column-limit.component';
import { TaskViewsComponent } from '../task-views/task-views.component';
import { ColumnLimits, SAVED_FILTER_KEYS, TaskBoardSettingsService, TaskFilters } from '../../../../core/services/task-board-settings.service';
import { TaskCalendarComponent } from '../task-calendar/task-calendar.component';
import { SimilarTasksComponent } from '../similar-tasks/similar-tasks.component';
import { TaskCardComponent } from '../task-card/task-card.component';
import { LoadingPanelComponent } from '../../../../shared/ui/loading-panel/loading-panel.component';
import { TaskCreateModalComponent } from '../task-create-modal/task-create-modal.component';
import { TaskDetailDrawerComponent } from '../task-detail-drawer/task-detail-drawer.component';
import { TaskEditModalComponent } from '../task-edit-modal/task-edit-modal.component';

/** Changes close together cause one refresh. */
const LIVE_REFRESH_MS = 800;
/** The API returns at most 100 tasks at a time; a month stops at five such pages. */
const CALENDAR_PAGES = 5;

@Component({
  selector: 'app-task-board',
  standalone: true,
  imports: [
    CommonModule,
    DragDropModule,
    CustomSelectComponent,
    ColumnLimitComponent,
    TaskViewsComponent,
    TaskCalendarComponent,
    TaskCardComponent,
    TaskCreateModalComponent,
    TaskDetailDrawerComponent,
    SimilarTasksComponent,
    TaskEditModalComponent,
    LoadingPanelComponent
  ],
  templateUrl: './task-board.component.html',
  styleUrl: './task-board.component.scss'
})
export class TaskBoardComponent {
  private readonly projectService = inject(ProjectService);
  private readonly templateService = inject(TaskTemplateService);
  readonly templates = signal<TaskTemplate[]>([]);
  private readonly taskService = inject(TaskService);
  private readonly attachments = inject(AttachmentService);
  private readonly statusPresets = {
    focus: [
      TASK_STATUS_IDS.MOI_TAO,
      TASK_STATUS_IDS.CHO_TIEP_NHAN,
      TASK_STATUS_IDS.DANG_XU_LY,
      TASK_STATUS_IDS.CHO_PHE_DUYET,
      TASK_STATUS_IDS.QUA_HAN
    ],
    active: [
      TASK_STATUS_IDS.CHO_TIEP_NHAN,
      TASK_STATUS_IDS.DANG_XU_LY,
      TASK_STATUS_IDS.CHO_PHE_DUYET,
      TASK_STATUS_IDS.HOAN_THANH,
      TASK_STATUS_IDS.TAM_DUNG,
      TASK_STATUS_IDS.QUA_HAN
    ],
    closing: [TASK_STATUS_IDS.HOAN_THANH, TASK_STATUS_IDS.DONG, TASK_STATUS_IDS.HUY]
  } as const;

  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly realtime = inject(RealtimeNotificationService);
  private readonly settings = inject(TaskBoardSettingsService);
  private readonly destroyRef = inject(DestroyRef);
  readonly tasks = signal<Task[]>([]);
  readonly total = signal(0);
  readonly loading = signal(false);
  /** Waiting with nothing to show yet; a refresh of the same page keeps its cards on screen. */
  readonly firstLoad = computed(() => this.loading() && !this.tasks().length);
  private loadedQuery?: TaskListQuery;
  readonly listError = signal('');
  readonly query = signal<TaskListQuery>({ page: 1, pageSize: 25, sort: 'createdAt', direction: 'desc' });
  readonly activeFilterCount = computed(() => {
    const query = this.query();
    const dates = this.calendarMonth() ? [] : [query.dueFrom, query.dueTo];
    return [query.departmentId, query.projectId, query.assigneeId, query.tag, query.due, ...dates].filter(Boolean).length;
  });
  readonly filtersOpen = signal(false);
  /** yyyy-MM while the calendar is shown, null for the board. */
  readonly calendarMonth = signal<string | null>(null);
  readonly tagOptions = computed(() => [...new Set([...(this.formOptions().tags ?? []), ...this.tasks().flatMap((task) => task.tags ?? []), ...(this.query().tag ? [this.query().tag!] : [])])]
    .sort((first, second) => first.localeCompare(second, 'vi')));
  /** The filters in the address, as a saved view would keep them. */
  readonly filters = signal<TaskFilters>({});
  /** Limits belong to one department: the one chosen, or the only one this user has. */
  readonly boardDepartment = computed(() => {
    const own = this.formOptions().departments ?? [];
    return this.query().departmentId ?? (own.length === 1 ? own[0].id : null);
  });
  readonly columnLimits = signal<ColumnLimits | null>(null);
  readonly limitedStatusIds: number[] = [TASK_STATUS_IDS.CHO_TIEP_NHAN, TASK_STATUS_IDS.DANG_XU_LY, TASK_STATUS_IDS.CHO_PHE_DUYET];
  private limitTicket = 0;
  private dragging = false;
  private stale = false;
  private loadStartedAt = 0;
  readonly pageCount = computed(() => Math.ceil(this.total() / this.query().pageSize));
  private sequence = 0;
  private searchTimer?: ReturnType<typeof setTimeout>;
  private destroyed = false;

  constructor() {
    this.destroyRef.onDestroy(() => { this.destroyed = true; ++this.sequence; clearTimeout(this.searchTimer); });
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(params => {
      const integer = (key: string, fallback: number, max = Number.MAX_SAFE_INTEGER) => {
        const n = Number(params.get(key)); return Number.isSafeInteger(n) && n > 0 && n <= max ? n : fallback;
      };
      // P2-04: a notification links to /tasks?taskId=...; the detail endpoint rechecks access.
      const linkedTask = params.get('taskId');
      if (linkedTask && linkedTask !== this.selectedTask()?.id) void this.openTaskById(linkedTask);
      const view = params.get('view');
      const due = params.get('due');
      this.filters.set(Object.fromEntries(SAVED_FILTER_KEYS.flatMap((key) => params.get(key) ? [[key, params.get(key)!]] : [])));
      this.statusView.set(view === 'active' || view === 'closing' || view === 'all' ? view : 'focus');
      this.search.set(params.get('search') ?? '');
      this.filterPriority.set(params.has('priorityId') ? integer('priorityId', 0, 4) || null : null);
      const sort = params.get('sort'); const direction = params.get('direction');
      const month = params.get('month');
      const calendar = params.get('mode') === 'calendar' ? (isMonth(month) ? month : isoDay(new Date()).slice(0, 7)) : null;
      const days = calendar ? monthDays(calendar) : [];
      this.calendarMonth.set(calendar);
      this.query.set({ page: integer('page', 1), pageSize: integer('pageSize', 25, 100),
        search: this.search(), priorityId: this.filterPriority() ?? undefined,
        departmentId: params.has('departmentId') ? integer('departmentId', 0) || undefined : undefined,
        projectId: params.get('projectId') || undefined, assigneeId: params.get('assigneeId') || undefined,
        dueFrom: params.get('dueFrom') || undefined, dueTo: params.get('dueTo') || undefined,
        sort: ['createdAt','updatedAt','dueDate','title','priority','progress'].includes(sort ?? '') ? sort as TaskListQuery['sort'] : 'createdAt',
        direction: direction === 'asc' ? 'asc' : 'desc',
        tag: params.get('tag') || undefined,
        due: due === 'overdue' || due === 'soon' ? due : undefined,
        statusIds: this.statusView() === 'all' ? [] : [...this.statusPresets[this.statusView() as 'focus' | 'active' | 'closing']],
        ...(calendar ? { page: 1, pageSize: 100, sort: 'dueDate' as const, direction: 'asc' as const, dueFrom: isoDay(days[0]), dueTo: isoDay(days.at(-1)!) } : {})
      });
    });
    effect(() => { const query = this.query(); this.taskService.listRevision(); untracked(() => void this.loadPage(query)); });

    effect(() => { this.boardDepartment(); untracked(() => { this.columnLimits.set(null); void this.loadLimits(); }); });

    let signalAt = 0;
    const live = this.realtime.tasksChanged$.pipe(takeUntilDestroyed());
    live.subscribe(() => { signalAt = Date.now(); });
    live.pipe(auditTime(LIVE_REFRESH_MS)).subscribe(() => { if (signalAt >= this.loadStartedAt) this.refreshQuietly(); });
    const onVisible = () => { if (this.stale) this.refreshQuietly(); };
    document.addEventListener('visibilitychange', onVisible);
    this.destroyRef.onDestroy(() => document.removeEventListener('visibilitychange', onVisible));
  }

  /** Someone changed a task: fetch the same page again without a spinner, but never under a card being dragged. */
  private refreshQuietly() {
    if (this.dragging || document.hidden || this.loading()) { this.stale = true; return; }
    this.stale = false;
    void this.loadPage(this.query(), true);
  }
  startDrag() { this.dragging = true; }
  endDrag() {
    this.dragging = false;
    // The drop itself is handled first.
    setTimeout(() => { if (this.stale && !this.destroyed) this.refreshQuietly(); });
  }

  private async fetch(query: TaskListQuery, background: boolean) {
    const page = (number: number) => background
      ? this.taskService.getPage({ ...query, page: number }, true) : this.taskService.getPage({ ...query, page: number });
    const first = await page(query.page);
    if (!this.calendarMonth()) return first;
    const items = [...first.items];
    for (let next = 2; next <= CALENDAR_PAGES && items.length < first.total; next++) items.push(...(await page(next)).items);
    return { ...first, items };
  }

  async loadPage(query = this.query(), background = false) {
    const ticket = ++this.sequence;
    this.loadStartedAt = Date.now();
    if (!background) { this.loading.set(true); this.listError.set(''); }
    if (query !== this.loadedQuery) this.tasks.set([]);
    // The counts next to the limits move with the tasks.
    if (query === this.loadedQuery) void this.loadLimits();
    this.loadedQuery = query;
    try {
      const result = await this.fetch(query, background);
      if (ticket !== this.sequence || this.destroyed) return;
      if (result.total > 0 && query.page > Math.ceil(result.total / query.pageSize)) {
        this.applyQuery({ page: Math.ceil(result.total / query.pageSize) }); return;
      }
      this.total.set(result.total); this.tasks.set(result.items); this.taskService.cachePage(result.items);
    } catch {
      // A failed background refresh leaves what is on screen; the next change tries again.
      if (background) return;
      if (ticket === this.sequence && !this.destroyed) { this.tasks.set([]); this.total.set(0); this.listError.set('Không thể tải danh sách công việc. Vui lòng thử lại.'); }
    } finally {
      if (ticket === this.sequence && !this.destroyed) {
        this.loading.set(false);
        if (this.stale) this.refreshQuietly();
      }
    }
  }
  async loadLimits() {
    const department = this.boardDepartment();
    const ticket = ++this.limitTicket;
    if (!department) { this.columnLimits.set(null); return; }
    try {
      const limits = await this.settings.getLimits(department);
      if (ticket === this.limitTicket && !this.destroyed) this.columnLimits.set(limits);
    } catch { /* The board works without them; the next refresh asks again. */ }
  }
  limitOf(statusId: number) { return this.columnLimits()?.limits.find((item) => item.statusId === statusId); }
  async saveLimit(statusId: number, maxTasks: number | null) {
    const department = this.boardDepartment();
    if (!department) return;
    try {
      await this.settings.setLimit(department, statusId, maxTasks);
      this.showNote(maxTasks === null ? `Đã bỏ giới hạn của cột "${this.getStatusLabel(statusId)}".` : `Cột "${this.getStatusLabel(statusId)}" giới hạn ${maxTasks} việc.`, true);
    } catch { this.showNote('Chưa lưu được giới hạn của cột. Vui lòng thử lại.'); }
    await this.loadLimits();
  }
  /** Swaps every filter for those of a view; the calendar stays a calendar. */
  applyView(filters: TaskFilters) {
    clearTimeout(this.searchTimer);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { ...filters, ...(this.calendarMonth() ? { mode: 'calendar', month: this.calendarMonth() } : {}) } });
  }
  applyQuery(changes: Record<string, string | number | null>) {
    clearTimeout(this.searchTimer);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { page: 1, ...changes }, queryParamsHandling: 'merge' });
  }
  onSearch(value: string) {
    this.search.set(value); clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.applyQuery({ search: value.trim() || null }), 300);
  }
  changePage(delta: number) { this.applyQuery({ page: this.query().page + delta }); }

  readonly formOptions = this.taskService.formOptions;
  readonly permissions = computed(() => this.formOptions().permissions ?? NO_TASK_PERMISSIONS);
  readonly optionsError = this.taskService.loadError;
  reloadOptions() { return this.taskService.loadFromApi(); }

  readonly selectedTask = signal<Task | null>(null);
  readonly editingTask = signal<Task | null>(null);
  readonly isCreateModalOpen = signal(false);
  readonly transitionMessage = signal('');
  readonly transitionOk = signal(false);
  readonly creating = signal(false);
  readonly createError = signal('');
  readonly savingEdit = signal(false);
  readonly editError = signal('');
  readonly loadingEdit = signal(false);
  /** The card whose details are being fetched. */
  readonly openingTaskId = signal<Task['id'] | null>(null);

  readonly search = signal('');
  readonly filterPriority = signal<number | null>(null);
  readonly statusView = signal<'focus' | 'active' | 'closing' | 'all'>('focus');

  readonly projectOptions = computed(() => this.projectService.getProjectOptions());
  readonly openProjectOptions = computed(() => this.projectOptions().filter((project) => !project.ended));
  readonly priorityFilterOptions: CustomSelectOption<number | null>[] = [
    { value: null, label: 'Tất cả' },
    { value: 1, label: 'Thấp' },
    { value: 2, label: 'Trung bình' },
    { value: 3, label: 'Cao' },
    { value: 4, label: 'Khẩn cấp' }
  ];
  readonly nextTaskCode = computed(() => 'Tự động khi lưu');

  readonly statuses = TASK_STATUS_DEFINITIONS;
  readonly canManageClosedTasks = computed(() => this.permissions().canReopen);
  readonly statusViewOptions = [
    { value: 'focus' as const, label: 'Trọng tâm', helper: 'Giữ các trạng thái cần theo dõi nhiều nhất' },
    { value: 'active' as const, label: 'Đang xử lý', helper: 'Nhóm các trạng thái vận hành trong ngày' },
    { value: 'closing' as const, label: 'Kết thúc', helper: 'Các việc đã chốt, hủy hoặc đóng' },
    { value: 'all' as const, label: 'Tất cả', helper: 'Không lọc theo trạng thái' }
  ];
  readonly visibleStatuses = computed(() => {
    const mode = this.statusView();

    if (mode === 'all') {
      return this.statuses;
    }

    const visibleIds =
      mode === 'focus'
        ? this.statusPresets.focus
        : mode === 'active'
          ? this.statusPresets.active
          : this.statusPresets.closing;

    return this.statuses.filter((status) => visibleIds.includes(status.id as never));
  });

  readonly filteredTasks = this.tasks;
  readonly labelClass = labelClass;

  readonly summaryCards = computed(() => {
    const tasks = this.filteredTasks();
    const scope = this.calendarMonth() ? 'Có hạn trong các tuần này' : 'Trong trang đang xem';
    const overdueCount = tasks.filter((task) => this.getDueState(task) === 'overdue').length;
    const completionRate = tasks.length
      ? Math.round(tasks.reduce((sum, task) => sum + task.progress, 0) / tasks.length)
      : 0;

    return [
      {
        label: this.calendarMonth() ? 'Công việc trên lịch' : 'Công việc trong trang',
        value: tasks.length,
        helper: scope
      },
      {
        label: 'Trễ hạn',
        value: overdueCount,
        helper: scope
      },
      {
        label: 'Tiến độ trung bình',
        value: `${completionRate}%`,
        helper: scope
      }
    ];
  });

  onPriorityChange(value: string | number | null | Array<string | number>) {
    this.applyQuery({ priorityId: typeof value === 'number' ? value : null });
  }

  clearFilters() {
    clearTimeout(this.searchTimer);
    void this.router.navigate([], { relativeTo: this.route, queryParams: this.calendarMonth() ? { mode: 'calendar', month: this.calendarMonth() } : {} });
    this.transitionMessage.set('');
  }
  showCalendar(month = isoDay(new Date()).slice(0, 7)) { this.applyQuery({ mode: 'calendar', month }); }
  showBoard() { this.applyQuery({ mode: null, month: null }); }
  setStatusView(view: 'focus' | 'active' | 'closing' | 'all') { this.applyQuery({ view }); }

  getTasks(statusId: number) {
    return this.filteredTasks().filter((task) => task.statusId === statusId);
  }

  getConnectedDropLists(currentStatusId: number) {
    const allowedStatusIds = getAllowedNextStatusIds(currentStatusId, this.canManageClosedTasks(), this.permissions().canClose);

    return this.visibleStatuses()
      .filter((status) => allowedStatusIds.includes(status.id))
      .map((status) => this.getDropListId(status.id));
  }

  getDropListId(statusId: number) {
    return `task-column-${statusId}`;
  }

  getTrackByTaskId(_: number, task: Task) {
    return task.id;
  }

  async openTask(task: Task) {
    await this.openTaskById(task.id);
  }

  async openTaskById(taskId: Task['id']) {
    this.openingTaskId.set(taskId);
    try { this.selectedTask.set(await this.taskService.loadTaskDetail(taskId)); }
    catch { this.showNote('Không thể tải chi tiết công việc. Vui lòng thử lại.'); }
    finally { if (this.openingTaskId() === taskId) this.openingTaskId.set(null); }
  }

  closeDrawer() {
    this.selectedTask.set(null);
    if (this.route.snapshot.queryParamMap.has('taskId')) {
      void this.router.navigate([], { relativeTo: this.route, queryParams: { taskId: null }, queryParamsHandling: 'merge' });
    }
  }

  async openEdit(task: Task) {
    if (this.loadingEdit() || this.savingEdit()) return;
    if (!task.canEdit) {
      this.showNote('Bạn không có quyền sửa công việc này.');
      return;
    }

    this.loadingEdit.set(true);
    this.openingTaskId.set(task.id);
    this.editError.set('');
    this.showNote('Đang tải thông tin công việc...', true);
    try {
      this.editingTask.set(await this.taskService.loadTaskDetail(task.id));
      this.transitionMessage.set('');
    } catch {
      this.showNote('Không thể tải công việc. Công việc có thể đã bị xóa hoặc bạn không còn quyền truy cập.');
    } finally { this.loadingEdit.set(false); this.openingTaskId.set(null); }
  }

  openCreateModal() {
    this.isCreateModalOpen.set(true);
    // The form works without templates, so a failure here only hides the list.
    void this.templateService.list().then((items) => this.templates.set(items), () => this.templates.set([]));
  }

  closeCreateModal() {
    if (!this.creating()) this.isCreateModalOpen.set(false);
  }

  async createTask(payload: CreateTaskInput) {
    if (this.creating()) return;
    this.creating.set(true); this.createError.set('');
    try {
      const result = await this.taskService.createTask(payload);
      if (!result.success) { this.createError.set(result.message ?? 'Không thể tạo công việc.'); return; }
      // The task is saved from here on: a file that does not arrive must not look like a failed task.
      const files = payload.files ?? [];
      const failed = result.task ? await this.attachments.uploadAll(result.task.id, files) : files.map((file) => file.name);
      this.isCreateModalOpen.set(false);
      if (result.task) this.selectedTask.set(result.task);
      if (failed.length) this.showNote(`Đã tạo công việc, nhưng chưa tải lên được ${failed.join(', ')}. Hãy thêm lại ở phần Tệp đính kèm của công việc.`);
      else this.showNote(result.message ?? 'Đã tạo công việc.', true);
    } finally { this.creating.set(false); }
  }

  closeEditModal() {
    if (this.savingEdit()) return;
    this.editingTask.set(null);
    this.editError.set('');
  }

  async saveTask(updated: Task) {
    if (this.savingEdit()) return;
    this.savingEdit.set(true);
    this.editError.set('');
    try {
      const result = await this.taskService.updateTask(updated);
      if (!result.success) {
        this.editError.set(result.message ?? 'Không thể cập nhật công việc.');
        return;
      }
      if (this.selectedTask()?.id === result.task?.id) this.selectedTask.set(result.task!);
      this.editingTask.set(null);
      this.showNote(result.message ?? 'Đã lưu thay đổi.', true);
    } catch {
      this.editError.set('Không thể cập nhật công việc. Vui lòng thử lại.');
    } finally {
      this.savingEdit.set(false);
    }
  }

  handleTaskChanged(task: Task) {
    this.selectedTask.set(task);
    void this.loadPage();
    this.transitionMessage.set('');
  }

  handleTaskCreated(task: Task) {
    this.selectedTask.set(task);
    this.setStatusView('all');
    this.transitionMessage.set('');
  }

  getDueState(task: Task) {
    return getTaskDueState(task);
  }

  getAssigneeLabel(task: Task) {
    if (!task.assigneeId) return 'Chưa phân công';
    return task.people?.find((person) => person.id === task.assigneeId)?.label
      ?? this.formOptions().users?.find((user) => user.id === task.assigneeId)?.label ?? 'Không xác định';
  }

  async drop(event: CdkDragDrop<Task[]>, newStatus: number) {
    if (event.previousContainer === event.container) {
      moveItemInArray(event.container.data, event.previousIndex, event.currentIndex);
      return;
    }

    const movedTask = event.previousContainer.data[event.previousIndex];
    if (!movedTask.canUpdate) {
      this.showNote('Bạn không có quyền chuyển trạng thái công việc này.');
      return;
    }

    if (!canTransitionTaskStatus(movedTask?.statusId, newStatus, this.canManageClosedTasks(), this.permissions().canClose)) {
      this.showNote(
        `Không thể chuyển từ "${this.getStatusLabel(movedTask?.statusId)}" sang "${this.getStatusLabel(newStatus)}".`
      );
      return;
    }

    if (movedTask.blockedByCount && TASK_COMPLETED_STATUS_IDS.includes(newStatus)) {
      this.showNote(`Chưa hoàn thành được "${movedTask.title}": còn ${movedTask.blockedByCount} việc phải xong trước.`);
      return;
    }

    const limit = movedTask.departmentId === this.boardDepartment() ? this.limitOf(newStatus) : undefined;
    const result = await this.taskService.changeStatus(movedTask.id, newStatus);
    if (result.success && limit && limit.current >= limit.maxTasks) {
      this.showNote(`Đã chuyển, nhưng cột "${this.getStatusLabel(newStatus)}" vượt giới hạn ${limit.maxTasks} việc. Nên hoàn thành bớt trước khi nhận thêm.`);
    } else
      this.showNote(result.message ?? (result.success ? 'Đã chuyển trạng thái.' : 'Không thể chuyển trạng thái.'), result.success);
    if (result.success && result.task && this.selectedTask()?.id === result.task.id) this.selectedTask.set(result.task);
  }

  /** The deadline just moved on the calendar, and the day it came from. */
  readonly lastMove = signal<{ task: Task; day: string } | null>(null);
  async moveDeadline(task: Task, day: string, undoable = true) {
    const from = task.dueDate, before = from ? isoDay(from) : '';
    if (!from || day === before) return;
    const [year, month, date] = day.split('-').map(Number);
    const label = `${day.slice(8)}/${day.slice(5, 7)}/${year}`;
    if (task.startDate && day < isoDay(task.startDate)) {
      this.showNote(`Không chuyển được "${task.title}" sang ${label}: công việc bắt đầu ngày ${isoDay(task.startDate).split('-').reverse().join('/')}.`);
      return;
    }
    // Shown on the new day at once; put back if the server refuses.
    const place = (dueDate: Date) => this.tasks.update((items) => items.map((item) => item.id === task.id ? { ...item, dueDate } : item));
    place(new Date(year, month - 1, date));
    this.showNote('Đang chuyển hạn...', true);
    const result = await this.taskService.setDueDate(task.id, day, task.revision ?? 0);
    if (!result.success) { place(from); this.showNote(result.message ?? 'Không chuyển được hạn.'); return; }
    this.showNote(result.message ?? `Đã chuyển hạn "${task.title}" sang ${label}.`, true);
    if (undoable && result.task) this.lastMove.set({ task: result.task, day: before });
  }

  private showNote(message: string, ok = false) {
    this.lastMove.set(null);
    this.transitionOk.set(ok);
    this.transitionMessage.set(message);
  }

  getStatusLabel(statusId?: number) {
    return this.statuses.find((status) => status.id === statusId)?.label ?? 'Chưa xác định';
  }
}
