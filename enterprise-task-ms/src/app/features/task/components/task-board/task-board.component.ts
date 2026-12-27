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
  TASK_STATUS_IDS,
  TASK_STATUS_DEFINITIONS
} from '../../../../core/constants/task-status.constants';
import { CreateTaskInput, NO_TASK_PERMISSIONS } from '../../../../core/models/task-form.model';
import { Task } from '../../../../core/models/task.model';
import { getTaskDueState } from '../../../../core/utils/task-due';
import { ProjectService } from '../../../../core/services/project.service';
import { TaskService } from '../../../../core/services/task.service';
import {
  CustomSelectComponent,
  CustomSelectOption
} from '../../../../shared/ui/custom-select/custom-select.component';
import { TaskCardComponent } from '../task-card/task-card.component';
import { LoadingPanelComponent } from '../../../../shared/ui/loading-panel/loading-panel.component';
import { TaskCreateModalComponent } from '../task-create-modal/task-create-modal.component';
import { TaskDetailDrawerComponent } from '../task-detail-drawer/task-detail-drawer.component';
import { TaskEditModalComponent } from '../task-edit-modal/task-edit-modal.component';

@Component({
  selector: 'app-task-board',
  standalone: true,
  imports: [
    CommonModule,
    DragDropModule,
    CustomSelectComponent,
    TaskCardComponent,
    TaskCreateModalComponent,
    TaskDetailDrawerComponent,
    TaskEditModalComponent,
    LoadingPanelComponent
  ],
  templateUrl: './task-board.component.html',
  styleUrl: './task-board.component.scss'
})
export class TaskBoardComponent {
  private readonly projectService = inject(ProjectService);
  private readonly taskService = inject(TaskService);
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
    return [query.departmentId, query.projectId, query.assigneeId, query.dueFrom, query.dueTo].filter(Boolean).length;
  });
  readonly filtersOpen = signal(false);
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
      this.statusView.set(view === 'active' || view === 'closing' || view === 'all' ? view : 'focus');
      this.search.set(params.get('search') ?? '');
      this.filterPriority.set(params.has('priorityId') ? integer('priorityId', 0, 4) || null : null);
      const sort = params.get('sort'); const direction = params.get('direction');
      this.query.set({ page: integer('page', 1), pageSize: integer('pageSize', 25, 100),
        search: this.search(), priorityId: this.filterPriority() ?? undefined,
        departmentId: params.has('departmentId') ? integer('departmentId', 0) || undefined : undefined,
        projectId: params.get('projectId') || undefined, assigneeId: params.get('assigneeId') || undefined,
        dueFrom: params.get('dueFrom') || undefined, dueTo: params.get('dueTo') || undefined,
        sort: ['createdAt','updatedAt','dueDate','title','priority','progress'].includes(sort ?? '') ? sort as TaskListQuery['sort'] : 'createdAt',
        direction: direction === 'asc' ? 'asc' : 'desc',
        statusIds: this.statusView() === 'all' ? [] : [...this.statusPresets[this.statusView() as 'focus' | 'active' | 'closing']]
      });
    });
    effect(() => { const query = this.query(); this.taskService.listRevision(); untracked(() => void this.loadPage(query)); });
  }
  async loadPage(query = this.query()) {
    const ticket = ++this.sequence;
    this.loading.set(true); this.listError.set('');
    if (query !== this.loadedQuery) this.tasks.set([]);
    this.loadedQuery = query;
    try {
      const result = await this.taskService.getPage(query);
      if (ticket !== this.sequence || this.destroyed) return;
      if (result.total > 0 && query.page > Math.ceil(result.total / query.pageSize)) {
        this.applyQuery({ page: Math.ceil(result.total / query.pageSize) }); return;
      }
      this.total.set(result.total); this.tasks.set(result.items); this.taskService.cachePage(result.items);
    } catch {
      if (ticket === this.sequence && !this.destroyed) { this.tasks.set([]); this.total.set(0); this.listError.set('Không thể tải danh sách công việc. Vui lòng thử lại.'); }
    } finally { if (ticket === this.sequence && !this.destroyed) this.loading.set(false); }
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

  readonly summaryCards = computed(() => {
    const tasks = this.filteredTasks();
    const overdueCount = tasks.filter((task) => this.getDueState(task) === 'overdue').length;
    const completionRate = tasks.length
      ? Math.round(tasks.reduce((sum, task) => sum + task.progress, 0) / tasks.length)
      : 0;

    return [
      {
        label: 'Công việc trong trang',
        value: tasks.length,
        helper: 'Chỉ tính trang đang xem'
      },
      {
        label: 'Trễ hạn',
        value: overdueCount,
        helper: 'Trong trang đang xem'
      },
      {
        label: 'Tiến độ trung bình',
        value: `${completionRate}%`,
        helper: 'Chỉ tính trang đang xem'
      }
    ];
  });

  onPriorityChange(value: string | number | null | Array<string | number>) {
    this.applyQuery({ priorityId: typeof value === 'number' ? value : null });
  }

  clearFilters() {
    clearTimeout(this.searchTimer);
    void this.router.navigate([], { relativeTo: this.route, queryParams: {} });
    this.transitionMessage.set('');
  }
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
      this.isCreateModalOpen.set(false);
      if (result.task) this.selectedTask.set(result.task);
      this.showNote(result.message ?? 'Đã tạo công việc.', true);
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

    const result = await this.taskService.changeStatus(movedTask.id, newStatus);
    this.showNote(result.message ?? (result.success ? 'Đã chuyển trạng thái.' : 'Không thể chuyển trạng thái.'), result.success);
    if (result.success && result.task && this.selectedTask()?.id === result.task.id) this.selectedTask.set(result.task);
  }

  private showNote(message: string, ok = false) {
    this.transitionOk.set(ok);
    this.transitionMessage.set(message);
  }

  getStatusLabel(statusId?: number) {
    return this.statuses.find((status) => status.id === statusId)?.label ?? 'Chưa xác định';
  }
}
