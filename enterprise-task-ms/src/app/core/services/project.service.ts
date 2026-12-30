import { HttpClient } from '@angular/common/http';
import { Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL } from '../constants/app.constants';
import { ListPage } from '../models/list-page.model';
import { EntityId } from '../models/common-id.model';
import { Project, SaveProject, isProjectEnded } from '../models/project.model';

/** Project names for pickers. The project screen reads its own page, with figures, from the same endpoint. */
@Injectable({ providedIn: 'root' })
export class ProjectService {
  readonly projects = signal<Project[]>([]);

  constructor(private readonly http: HttpClient) {
    void this.loadFromApi();
  }

  async loadFromApi() {
    try {
      const projects = await firstValueFrom(this.http.get<ListPage<Project>>(`${API_BASE_URL}/projects?pageSize=100`));
      this.projects.set(projects.items);
    } catch {
      // The project screen reports its own load error; pickers simply stay empty.
      this.projects.set([]);
    }
  }

  async canCreate() {
    return (await firstValueFrom(this.http.get<{ canCreate: boolean }>(`${API_BASE_URL}/projects/permissions`))).canCreate;
  }

  /** Creates the project when it has no id yet. Resolves with its id. */
  async save(id: EntityId | null, project: SaveProject) {
    const url = `${API_BASE_URL}/projects`;
    const saved = await firstValueFrom(id ? this.http.put<{ id: EntityId }>(`${url}/${id}`, project) : this.http.post<{ id: EntityId }>(url, project));
    void this.loadFromApi();
    return saved.id;
  }

  /** Ended projects stay in the list, marked: old tasks belong to them, but new work cannot. */
  getProjectOptions() {
    return this.projects().map((project) => ({
      value: project.id,
      label: `${project.code ?? `DA-${project.id}`} - ${project.name}${isProjectEnded(project.status) ? ' (đã kết thúc)' : ''}`,
      ended: isProjectEnded(project.status)
    }));
  }
}