import { HttpClient } from '@angular/common/http';
import { Injectable, computed, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL } from '../constants/app.constants';
import { TASK_STATUS_IDS, TASK_TERMINAL_STATUS_IDS } from '../constants/task-status.constants';
import { EntityId } from '../models/common-id.model';
import { Project } from '../models/project.model';
import { ListPage } from '../models/list-page.model';
import { Task } from '../models/task.model';
import { TaskService } from './task.service';

export interface ProjectOverview {
  project: Project;
  tasks: Task[];
  taskCount: number;
  completionRate: number;
  overdueCount: number;
  activeCount: number;
}

@Injectable({ providedIn: 'root' })
export class ProjectService {
  readonly projects = signal<Project[]>([]);

  readonly overviews = computed(() =>
    this.projects().map((project) => this.createOverview(project, this.taskService.tasks()))
  );

  constructor(
    private readonly taskService: TaskService,
    private readonly http: HttpClient
  ) {
    void this.loadFromApi();
  }

  async loadFromApi() {
    try {
      const projects = await firstValueFrom(this.http.get<ListPage<Project>>(`${API_BASE_URL}/projects?pageSize=100`));
      this.projects.set(
        projects.items.map((project) => ({
          ...project,
          startDate: project.startDate ? new Date(project.startDate) : undefined,
          endDate: project.endDate ? new Date(project.endDate) : undefined,
          createdAt: new Date(project.createdAt),
          updatedAt: project.updatedAt ? new Date(project.updatedAt) : undefined
        }))
      );
    } catch {
      // The project screen reports its own load error; pickers simply stay empty.
      this.projects.set([]);
    }
  }

  getProjectOptions() {
    return this.projects().map((project) => ({
      value: project.id,
      label: `${project.code ?? `DA-${project.id}`} - ${project.name}`
    }));
  }

  getOverview(projectId: EntityId) {
    const project = this.projects().find((item) => item.id === projectId);
    return project ? this.createOverview(project, this.taskService.tasks()) : null;
  }

  getTasksByProjectId(projectId: EntityId) {
    return this.taskService.tasks().filter((task) => task.projectId === projectId);
  }

  createOverview(project: Project, tasks: Task[]): ProjectOverview {
    const projectTasks = tasks.filter((task) => task.projectId === project.id);
    const completionRate = projectTasks.length
      ? Math.round(projectTasks.reduce((sum, task) => sum + task.progress, 0) / projectTasks.length)
      : 0;

    return {
      project,
      tasks: projectTasks,
      taskCount: projectTasks.length,
      completionRate,
      overdueCount: projectTasks.filter((task) => this.isOverdue(task)).length,
      activeCount: projectTasks.filter((task) => !TASK_TERMINAL_STATUS_IDS.includes(task.statusId ?? -1)).length
    };
  }

  private isOverdue(task: Task) {
    if (task.statusId === TASK_STATUS_IDS.QUA_HAN) {
      return true;
    }

    if (!task.dueDate) {
      return false;
    }

    return new Date(task.dueDate).getTime() < Date.now();
  }
}
