import { CommonModule } from '@angular/common';
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  CdkDragDrop,
  DragDropModule,
  moveItemInArray,
  transferArrayItem
} from '@angular/cdk/drag-drop';
import { MessageService } from 'primeng/api';
import { ToastModule } from 'primeng/toast';

import {
  canTransitionTaskStatus,
  getAllowedNextStatusIds,
  TASK_STATUS_IDS,
  TASK_STATUS_DEFINITIONS
} from '../../../../core/constants/task-status.constants';
import { CreateTaskInput } from '../../../../core/models/task-form.model';
import { TaskListQuery } from '../../../../core/models/task-api-contract.model';
import { Task } from '../../../../core/models/task.model';
import { AuthService } from '../../../../core/services/auth.service';
import { ProjectService } from '../../../../core/services/project.service';
import { TaskService } from '../../../../core/services/task.service';
import {
  CustomSelectComponent,
  CustomSelectOption
} from '../../../../shared/ui/custom-select/custom-select.component';
import { TaskCardComponent } from '../task-card/task-card.component';
import { TaskCreateModalComponent } from '../task-create-modal/task-create-modal.component';
import { TaskDetailDrawerComponent } from '../task-detail-drawer/task-detail-drawer.component';
import { TaskEditModalComponent } from '../task-edit-modal/task-edit-modal.component';

type TaskStatusView = 'focus' | 'active' | 'closing' | 'all';

@Component({
  selector: 'app-task-board',
  standalone: true,
  imports: [
    CommonModule,
    DragDropModule,
    CustomSelectComponent,
    ToastModule,
    TaskCardComponent,
    TaskCreateModalComponent,
    TaskDetailDrawerComponent,
    TaskEditModalComponent
  ],
  providers: [MessageService],
  templateUrl: './task-board.component.html',
  styleUrl: './task-board.component.scss'
})
export class TaskBoardComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly authService = inject(AuthService);
  private readonly projectService = inject(ProjectService);
  private readonly taskService = inject(TaskService);
  private readonly messageService = inject(MessageService);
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

  readonly tasks = this.taskService.tasks;
  readonly formOptions = this.taskService.formOptions;
  readonly taskPage = this.taskService.taskPage;
  readonly isTaskListLoading = this.taskService.isTaskListLoading;

  readonly selectedTask = signal<Task | null>(null);
  readonly editingTask = signal<Task | null>(null);
  readonly isCreateModalOpen = signal(false);
  readonly transitionMessage = signal('');

  readonly search = signal('');
  readonly filterPriority = signal<number | null>(null);
  readonly statusView = signal<TaskStatusView>('focus');

  readonly projectOptions = computed(() => this.projectService.getProjectOptions());
  readonly priorityFilterOptions: CustomSelectOption<number | null>[] = [
    { value: null, label: 'Tất cả' },
    { value: 1, label: 'Thấp' },
    { value: 2, label: 'Trung bình' },
    { value: 3, label: 'Cao' },
    { value: 4, label: 'Khẩn cấp' }
  ];
  readonly nextTaskCode = computed(() => {
    const numericIds = this.tasks()
      .map((task) => task.id)
      .filter((id): id is number => typeof id === 'number');
    const nextId = numericIds.length ? Math.max(...numericIds) + 1 : this.tasks().length + 1;
    return `CV-${String(nextId).padStart(4, '0')}`;
  });

  readonly statuses = TASK_STATUS_DEFINITIONS;
  readonly canManageClosedTasks = computed(() => this.authService.hasSpecialTaskPermission());
  readonly statusViewOptions = [
    { value: 'focus' as const, label: 'Trọng tâm', helper: 'Giữ các trạng thái cần theo dõi nhiều nhất' },
    { value: 'active' as const, label: 'Đang xử lý', helper: 'Nhóm các trạng thái vận hành trong ngày' },
    { value: 'closing' as const, label: 'Kết thúc', helper: 'Các việc đã chốt, hủy hoặc đóng' },
    { value: 'all' as const, label: 'Tất cả', helper: 'Hiển thị toàn bộ 10 trạng thái' }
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

  readonly filteredTasks = computed(() => this.tasks());
  readonly currentPage = computed(() => this.taskPage()?.page ?? this.taskService.taskListQuery().page ?? 1);
  readonly pageSize = computed(() => this.taskPage()?.pageSize ?? this.taskService.taskListQuery().pageSize ?? 20);
  readonly totalItems = computed(() => this.taskPage()?.totalItems ?? this.filteredTasks().length);
  readonly totalPages = computed(() => Math.max(1, this.taskPage()?.totalPages ?? 1));
  readonly pageLabel = computed(() => {
    const total = this.totalItems();
    if (!total) {
      return '0-0 / 0';
    }

    const start = (this.currentPage() - 1) * this.pageSize() + 1;
    const end = Math.min(start + this.filteredTasks().length - 1, total);
    return `${start}-${end} / ${total}`;
  });

  readonly summaryCards = computed(() => {
    const tasks = this.filteredTasks();
    const overdueCount = tasks.filter((task) => this.getDueState(task) === 'overdue').length;
    const completionRate = tasks.length
      ? Math.round(tasks.reduce((sum, task) => sum + task.progress, 0) / tasks.length)
      : 0;

    return [
      {
        label: 'Tổng công việc',
        value: tasks.length,
        helper: 'Đang hiển thị theo bộ lọc hiện tại'
      },
      {
        label: 'Trễ hạn',
        value: overdueCount,
        helper: 'Cần ưu tiên xử lý trước'
      },
      {
        label: 'Tiến độ trung bình',
        value: `${completionRate}%`,
        helper: 'Mức hoàn thành của cả bảng'
      }
    ];
  });

  ngOnInit() {
    this.route.queryParamMap
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((params) => {
        const search = params.get('search') ?? '';
        const priority = this.parseNumberParam(params.get('priority'));
        const page = this.parseNumberParam(params.get('page')) ?? 1;
        const pageSize = this.parseNumberParam(params.get('pageSize')) ?? 20;
        const statusView = this.parseStatusView(params.get('statusView'));

        this.search.set(search);
        this.filterPriority.set(priority);
        this.statusView.set(statusView);

        const query: TaskListQuery = {
          page,
          pageSize,
          search: search || undefined,
          priorityId: priority ?? undefined,
          sortBy: 'CreatedAt',
          sortDirection: 'Desc'
        };

        void this.taskService.loadTaskList(query, {
          includeSnapshotData: this.formOptions().departments.length === 0
        });
      });
  }

  onPriorityChange(value: string | number | null | Array<string | number>) {
    const priority = typeof value === 'number' ? value : null;
    this.filterPriority.set(priority);
    void this.updateQueryParams({ priority, page: 1 });
  }

  onSearchChange(value: string) {
    this.search.set(value);
    void this.updateQueryParams({ search: value.trim() || null, page: 1 });
  }

  clearFilters() {
    this.search.set('');
    this.filterPriority.set(null);
    this.statusView.set('focus');
    this.transitionMessage.set('');
    void this.updateQueryParams({ search: null, priority: null, statusView: null, page: null, pageSize: null });
  }

  setStatusView(view: TaskStatusView) {
    this.statusView.set(view);
    void this.updateQueryParams({ statusView: view === 'focus' ? null : view, page: 1 });
  }

  goToPage(page: number) {
    const nextPage = Math.min(Math.max(page, 1), this.totalPages());
    void this.updateQueryParams({ page: nextPage === 1 ? null : nextPage });
  }

  getTasks(statusId: number) {
    return this.filteredTasks().filter((task) => task.statusId === statusId);
  }

  getConnectedDropLists(currentStatusId: number) {
    const allowedStatusIds = getAllowedNextStatusIds(currentStatusId, this.canManageClosedTasks());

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

  openTask(task: Task) {
    this.selectedTask.set(task);
  }

  closeDrawer() {
    this.selectedTask.set(null);
  }

  openEdit(task: Task) {
    if (!this.authService.canEditTask(task)) {
      this.transitionMessage.set('Bạn không có quyền sửa công việc của bộ phận khác.');
      return;
    }

    this.editingTask.set({ ...task });
  }

  openCreateModal() {
    this.isCreateModalOpen.set(true);
  }

  closeCreateModal() {
    this.isCreateModalOpen.set(false);
  }

  async createTask(payload: CreateTaskInput) {
    const result = await this.taskService.createTask(payload);

    if (result.success && result.task) {
      this.transitionMessage.set('');
      this.messageService.add({
        severity: 'success',
        summary: 'Tạo công việc thành công',
        detail: result.task.title
      });
      this.isCreateModalOpen.set(false);
      this.selectedTask.set(result.task);
      return;
    }

    this.transitionMessage.set(result.message ?? 'Không thể tạo công việc.');
    this.messageService.add({
      severity: 'error',
      summary: 'Không thể tạo công việc',
      detail: result.message ?? 'Vui lòng kiểm tra API hoặc thử lại.'
    });
  }

  closeEditModal() {
    this.editingTask.set(null);
  }

  async saveTask(updated: Task) {
    const result = await this.taskService.updateTask(updated);
    if (!result.success) {
      this.transitionMessage.set(result.message ?? 'Không thể cập nhật công việc.');
      return;
    }

    if (result.task && this.selectedTask()?.id === result.task.id) {
      this.selectedTask.set(result.task);
    }

    this.editingTask.set(null);
    this.transitionMessage.set('');
  }

  handleTaskChanged(task: Task) {
    this.selectedTask.set(task);
    this.transitionMessage.set('');
  }

  handleTaskCreated(task: Task) {
    this.selectedTask.set(task);
    this.statusView.set('all');
    this.transitionMessage.set('');
    void this.taskService.loadTaskList();
  }

  handleTaskArchived(taskId: Task['id']) {
    if (this.selectedTask()?.id === taskId) {
      this.selectedTask.set(null);
    }

    this.transitionMessage.set('');
    void this.taskService.loadTaskList();
  }

  getDueState(task: Task): 'normal' | 'warning' | 'overdue' {
    if (task.statusId === TASK_STATUS_IDS.QUA_HAN) {
      return 'overdue';
    }

    if (!task.dueDate) {
      return 'normal';
    }

    const today = new Date();
    const due = new Date(task.dueDate);
    const diff = (due.getTime() - today.getTime()) / (1000 * 60 * 60 * 24);

    if (diff < 0) {
      return 'overdue';
    }

    if (diff <= 2) {
      return 'warning';
    }

    return 'normal';
  }

  drop(event: CdkDragDrop<Task[]>, newStatus: number) {
    if (event.previousContainer === event.container) {
      moveItemInArray(event.container.data, event.previousIndex, event.currentIndex);
      return;
    }

    const movedTask = event.previousContainer.data[event.previousIndex];
    if (!this.authService.canEditTask(movedTask)) {
      this.transitionMessage.set('Bạn không có quyền cập nhật công việc của bộ phận khác.');
      return;
    }

    if (!canTransitionTaskStatus(movedTask?.statusId, newStatus, this.canManageClosedTasks())) {
      this.transitionMessage.set(
        `Không thể chuyển từ "${this.getStatusLabel(movedTask?.statusId)}" sang "${this.getStatusLabel(newStatus)}".`
      );
      return;
    }

    transferArrayItem(
      event.previousContainer.data,
      event.container.data,
      event.previousIndex,
      event.currentIndex
    );

    const movedTaskInTarget = event.container.data[event.currentIndex];
    movedTaskInTarget.statusId = newStatus;
    this.transitionMessage.set('');

    this.taskService.replaceAll([...this.tasks()]);
  }

  getStatusLabel(statusId?: number) {
    return this.statuses.find((status) => status.id === statusId)?.label ?? 'Chưa xác định';
  }

  canEditTask(task: Task) {
    return this.authService.canEditTask(task);
  }

  private updateQueryParams(params: {
    search?: string | null;
    priority?: number | null;
    statusView?: TaskStatusView | null;
    page?: number | null;
    pageSize?: number | null;
  }) {
    return this.router.navigate([], {
      relativeTo: this.route,
      queryParams: {
        search: params.search === undefined ? this.search().trim() || null : params.search,
        priority: params.priority === undefined ? this.filterPriority() : params.priority,
        statusView: params.statusView === undefined
          ? (this.statusView() === 'focus' ? null : this.statusView())
          : params.statusView,
        page: params.page === undefined
          ? (this.currentPage() > 1 ? this.currentPage() : null)
          : params.page,
        pageSize: params.pageSize === undefined
          ? (this.pageSize() !== 20 ? this.pageSize() : null)
          : params.pageSize
      },
      replaceUrl: true
    });
  }

  private parseNumberParam(value: string | null) {
    if (!value) {
      return null;
    }

    const parsed = Number(value);
    return Number.isFinite(parsed) && parsed > 0 ? parsed : null;
  }

  private parseStatusView(value: string | null): TaskStatusView {
    return value === 'active' || value === 'closing' || value === 'all' ? value : 'focus';
  }
}
