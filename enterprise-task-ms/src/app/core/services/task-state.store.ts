import { Injectable, signal } from '@angular/core';

import { NO_TASK_PERMISSIONS, TaskFormOptions } from '../models/task-form.model';
import { TaskActivity } from '../models/task-activity.model';
import { Task } from '../models/task.model';

/** Client copy of server data. Starts empty: nothing is shown that the API did not return. */
@Injectable({ providedIn: 'root' })
export class TaskStateStore {
  readonly tasks = signal<Task[]>([]);
  readonly activities = signal<TaskActivity[]>([]);
  readonly formOptions = signal<TaskFormOptions>({
    taskTypes: [],
    departments: [],
    users: [],
    priorities: [],
    urgencyLevels: [],
    securityLevels: [],
    sources: [],
    permissions: NO_TASK_PERMISSIONS
  });
}