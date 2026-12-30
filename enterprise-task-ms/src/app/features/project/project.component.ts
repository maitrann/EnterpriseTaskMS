import { ServerListState } from '../../shared/ui/server-list-controls/server-list-state';
import { ServerListControlsComponent, ServerListPagerComponent } from '../../shared/ui/server-list-controls/server-list-controls.component';
import { LoadingPanelComponent } from '../../shared/ui/loading-panel/loading-panel.component';
import { PROJECT_STATUS_LABELS, Project } from '../../core/models/project.model';
import { ProjectService } from '../../core/services/project.service';
import { ProjectFormComponent } from './project-form.component';
import { CommonModule } from '@angular/common';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterModule } from '@angular/router';

import { getTaskStatusLabel } from '../../core/constants/task-status.constants';
import { EntityId } from '../../core/models/common-id.model';
import { Task } from '../../core/models/task.model';
import { getTaskDueState } from '../../core/utils/task-due';
import { TaskService } from '../../core/services/task.service';
import { TaskDetailDrawerComponent } from '../task/components/task-detail-drawer/task-detail-drawer.component';

@Component({
  selector: 'app-project',
  standalone: true,
  imports: [CommonModule, RouterModule, TaskDetailDrawerComponent, ProjectFormComponent, ServerListControlsComponent, ServerListPagerComponent, LoadingPanelComponent],
  templateUrl: './project.component.html',
  styleUrl: './project.component.scss'
})
export class ProjectComponent {
  private readonly taskService = inject(TaskService);
  private readonly projectService = inject(ProjectService);

  readonly statuses = Object.entries(PROJECT_STATUS_LABELS);
  readonly canCreate = signal(false);
  /** The open form; without a project it creates one. */
  readonly editing = signal<{ project: Project | null } | null>(null);
  readonly note = signal('');

  readonly list = new ServerListState<Project>('projects', items => items.map(p => ({ ...p,
    startDate: p.startDate ? new Date(p.startDate) : undefined, endDate: p.endDate ? new Date(p.endDate) : undefined,
    createdAt: new Date(p.createdAt), updatedAt: p.updatedAt ? new Date(p.updatedAt) : undefined })));
  readonly formOptions = this.taskService.formOptions;
  readonly selectedProjectId = signal<EntityId | null>(null);
  readonly selectedTask = signal<Task | null>(null);

  readonly selectedProject = computed<Project | null>(
    () => this.list.items().find((project) => project.id === this.selectedProjectId()) ?? this.list.items()[0] ?? null
  );

  /** Tasks of the selected project, asked from the server instead of filtered from whatever is loaded. */
  readonly projectTasks = signal<Task[]>([]);
  readonly tasksTotal = signal(0);
  readonly tasksLoading = signal(false);
  readonly tasksError = signal('');
  readonly openError = signal('');
  private taskTicket = 0;
  private tasksProjectId: EntityId | null = null;
  private seenRevision = this.taskService.listRevision();

  readonly summaryCards = computed(() => {
    const projects = this.list.items();
    const measured = projects.filter((project) => project.progress !== null);
    const average = Math.round(measured.reduce((sum, project) => sum + (project.progress ?? 0), 0) / measured.length);

    return [
      { label: 'Dự án', value: this.list.total(), helper: 'Theo bộ lọc hiện tại' },
      { label: 'Công việc', value: projects.reduce((sum, project) => sum + project.taskCount, 0), helper: 'Trong các dự án ở trang này' },
      { label: 'Tiến độ TB', value: measured.length ? `${average}%` : 'Chưa có', helper: 'Trung bình các dự án có công việc' }
    ];
  });

  constructor() {
    // Without an answer the button simply stays hidden.
    this.projectService.canCreate().then((value) => this.canCreate.set(value), () => undefined);
    effect(() => {
      const project = this.selectedProject();
      if (project) untracked(() => void this.loadTasks(project.id));
    });
    // A change saved in the drawer also moves the project figures.
    effect(() => {
      const revision = this.taskService.listRevision();
      if (revision === this.seenRevision) return;
      this.seenRevision = revision;
      untracked(() => void this.list.reload());
    });
  }

  openForm(project: Project | null) { this.note.set(''); this.editing.set({ project }); }

  async handleSaved(id: EntityId, created: boolean) {
    this.editing.set(null);
    this.selectedProjectId.set(id);
    await this.list.reload();
    this.note.set(created && !this.list.items().some((project) => project.id === id) ? 'Đã tạo dự án. Bộ lọc hiện tại đang ẩn dự án này.' : created ? 'Đã tạo dự án.' : 'Đã lưu dự án.');
  }

  statusLabel(status?: string) { return PROJECT_STATUS_LABELS[status ?? ''] ?? 'Chưa rõ'; }
  memberNames(project: Project) { return project.members.map((member) => member.name || 'Không rõ tên').join(', ') || 'Chưa có'; }

  async loadTasks(projectId: EntityId) {
    const ticket = ++this.taskTicket;
    const refresh = projectId === this.tasksProjectId;
    this.tasksProjectId = projectId;
    this.tasksLoading.set(true);
    this.tasksError.set('');
    if (!refresh) this.projectTasks.set([]);
    try {
      const page = await this.taskService.getPage({ page: 1, pageSize: 100, projectId: String(projectId), sort: 'dueDate', direction: 'asc' });
      if (ticket !== this.taskTicket) return;
      this.projectTasks.set(page.items);
      this.tasksTotal.set(page.total);
    } catch {
      if (ticket === this.taskTicket) this.projectTasks.set([]);
      if (ticket === this.taskTicket) this.tasksError.set('Không thể tải công việc của dự án. Vui lòng thử lại.');
    } finally {
      if (ticket === this.taskTicket) this.tasksLoading.set(false);
    }
  }

  selectProject(projectId: EntityId) {
    // Keep the same page row: picking a project must not refetch the list.
    this.selectedProjectId.set(projectId);
    this.selectedTask.set(null);
    this.openError.set('');
  }

  async openTask(task: Pick<Task, 'id'>) {
    this.openError.set('');
    try {
      this.selectedTask.set(await this.taskService.loadTaskDetail(task.id));
    } catch {
      this.openError.set('Không thể tải chi tiết công việc. Vui lòng thử lại.');
    }
  }

  closeTask() {
    this.selectedTask.set(null);
  }

  handleTaskChanged(task: Task) {
    this.selectedTask.set(task);
  }

  getStatusLabel(statusId?: number) {
    return getTaskStatusLabel(statusId);
  }

  getDepartmentLabel(departmentId?: number) {
    if (!departmentId) {
      return 'Chưa chọn';
    }

    return this.formOptions().departments.find((department) => department.id === departmentId)?.label ?? `PB-${departmentId}`;
  }

  getUserLabel(userId?: EntityId) {
    if (!userId) {
      return 'Chưa chọn';
    }

    return this.formOptions().users.find((user) => user.id === userId)?.label ?? 'Không xác định';
  }

  getDueClass(task: Task) {
    return getTaskDueState(task) === 'overdue' ? 'overdue' : 'normal';
  }
}
