import { HttpClient } from '@angular/common/http';
import { Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL } from '../constants/app.constants';
import { ListPage } from '../models/list-page.model';
import { Project } from '../models/project.model';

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

  getProjectOptions() {
    return this.projects().map((project) => ({
      value: project.id,
      label: `${project.code ?? `DA-${project.id}`} - ${project.name}`
    }));
  }
}