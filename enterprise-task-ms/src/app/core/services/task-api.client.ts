import { HttpClient, HttpContext, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL } from '../constants/app.constants';
import { BACKGROUND_REQUEST } from '../interceptors/loading.interceptor';
import { ArchivedTask, TaskDependencies } from '../models/task.model';
import { EntityId } from '../models/common-id.model';
import { SimilarTask, TaskRisk, TaskSuggestionQuery, TaskSuggestions } from '../models/task-suggestion.model';
import { TaskComment, TaskCommentPage, TaskCommentUser } from '../models/task-comment.model';
import { TaskFormOptions } from '../models/task-form.model';
import { TaskActivity } from '../models/task-activity.model';
import { ListPage, TaskListQuery } from '../models/list-page.model';
import {
  TaskDto, taskFromDto, TaskIdResponse, CreateTaskRequest, UpdateTaskRequest,
  UpdateTaskStatusRequest, TransferTaskAssigneeRequest, DuplicateTaskRequest,
  AddTaskCommentRequest, CreateTaskExtensionRequest, ReviewTaskExtensionRequest,
  CreateSubTaskRequest, UpdateSubTaskRequest
} from '../models/task-api.model';

@Injectable({ providedIn: 'root' })
export class TaskApiClient {
  constructor(private readonly http: HttpClient) {}

  async getPage(query: TaskListQuery, background = false) {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query)) {
      if (value == null || value === '') continue;
      if (Array.isArray(value)) { for (const id of value) params = params.append(key, id); }
      else params = params.set(key, value);
    }
    const page = await firstValueFrom(this.http.get<ListPage<TaskDto>>(`${API_BASE_URL}/tasks`, { params, context: new HttpContext().set(BACKGROUND_REQUEST, background) }));
    return { ...page, items: page.items.map(taskFromDto) };
  }

  async loadSnapshot() {
    const [tasks, activities, formOptions] = await Promise.all([
      this.getPage({ page: 1, pageSize: 25, sort: 'createdAt', direction: 'desc' }),
      firstValueFrom(this.http.get<TaskActivity[]>(`${API_BASE_URL}/tasks/activities`)),
      firstValueFrom(this.http.get<TaskFormOptions>(`${API_BASE_URL}/tasks/form-options`))
    ]);

    return { tasks: tasks.items, activities, formOptions };
  }

  async getTask(taskId: EntityId) {
    return taskFromDto(await firstValueFrom(this.http.get<TaskDto>(`${API_BASE_URL}/tasks/${taskId}`)));
  }
  async getActivities(taskId: EntityId) {
    const rows=await firstValueFrom(this.http.get<TaskActivity[]>(`${API_BASE_URL}/tasks/activities`,{params:{taskId:String(taskId)}}));
    return rows.map(row=>({...row,createdAt:new Date(row.createdAt)}));
  }

  createTask(payload: CreateTaskRequest) {
    return firstValueFrom(this.http.post<TaskIdResponse>(`${API_BASE_URL}/tasks`, payload));
  }

  updateTask(taskId: EntityId, payload: UpdateTaskRequest) {
    return firstValueFrom(this.http.put<void>(`${API_BASE_URL}/tasks/${taskId}`, payload));
  }

  setProgressMode(taskId: EntityId, payload: {autoSync: boolean; expectedRevision: number}) {
    return firstValueFrom(this.http.put<void>(`${API_BASE_URL}/tasks/${taskId}/progress-mode`,payload));
  }

  setDueDate(taskId: EntityId, payload: { dueDate: string; expectedRevision: number }) {
    return firstValueFrom(this.http.put<void>(`${API_BASE_URL}/tasks/${taskId}/due-date`, payload));
  }

  archiveTask(taskId: EntityId) {
    return firstValueFrom(this.http.post<void>(`${API_BASE_URL}/tasks/${taskId}/archive`, {}));
  }

  getArchived(search: string, page: number, pageSize = 25) {
    return firstValueFrom(this.http.get<ListPage<ArchivedTask>>(`${API_BASE_URL}/tasks/archived`, { params: { search, page, pageSize } }));
  }
  restoreTask(taskId: EntityId) {
    return firstValueFrom(this.http.post<void>(`${API_BASE_URL}/tasks/${taskId}/restore`, {}));
  }

  updateStatus(taskId: EntityId, payload: UpdateTaskStatusRequest) {
    return firstValueFrom(this.http.post<void>(`${API_BASE_URL}/tasks/${taskId}/status`, payload));
  }

  transferAssignee(taskId: EntityId, payload: TransferTaskAssigneeRequest) {
    return firstValueFrom(this.http.post<void>(`${API_BASE_URL}/tasks/${taskId}/assignee`, payload));
  }

  duplicateTask(taskId: EntityId, payload: DuplicateTaskRequest) {
    return firstValueFrom(this.http.post<TaskIdResponse>(`${API_BASE_URL}/tasks/${taskId}/duplicate`, payload));
  }

  getComments(taskId: EntityId, page = 1, pageSize = 25) {
    return firstValueFrom(this.http.get<TaskCommentPage>(`${API_BASE_URL}/tasks/${taskId}/comments`, { params: { page, pageSize } }));
  }
  getMentionCandidates(taskId: EntityId, isInternal: boolean, search = '', page = 1) {
    return firstValueFrom(this.http.get<ListPage<TaskCommentUser>>(`${API_BASE_URL}/tasks/${taskId}/comments/mention-candidates`,
      { params: { isInternal, search, page, pageSize: 25 } }));
  }

  addComment(taskId: EntityId, payload: AddTaskCommentRequest) {
    return firstValueFrom(this.http.post<TaskComment>(`${API_BASE_URL}/tasks/${taskId}/comments`, payload));
  }

  updateComment(taskId: EntityId, commentId: string, payload: { content: string; mentionedUserIds: string[] }) {
    return firstValueFrom(this.http.put<void>(`${API_BASE_URL}/tasks/${taskId}/comments/${commentId}`, payload));
  }
  deleteComment(taskId: EntityId, commentId: string) {
    return firstValueFrom(this.http.delete<void>(`${API_BASE_URL}/tasks/${taskId}/comments/${commentId}`));
  }

  requestExtension(taskId: EntityId, payload: CreateTaskExtensionRequest) {
    return firstValueFrom(this.http.post<TaskIdResponse>(`${API_BASE_URL}/tasks/${taskId}/extension-requests`, payload));
  }

  reviewExtension(taskId: EntityId, requestId: EntityId, payload: ReviewTaskExtensionRequest) {
    return firstValueFrom(this.http.post<void>(`${API_BASE_URL}/tasks/${taskId}/extension-requests/${requestId}/review`, payload));
  }

  getDependencies(taskId: EntityId) {
    return firstValueFrom(this.http.get<TaskDependencies>(`${API_BASE_URL}/tasks/${taskId}/dependencies`));
  }
  /** Advice beside the real content: no loading bar for it. */
  getRisk(taskId: EntityId) {
    return firstValueFrom(this.http.get<TaskRisk>(`${API_BASE_URL}/tasks/${taskId}/risk`, { context: new HttpContext().set(BACKGROUND_REQUEST, true) }));
  }
  getSuggestions(query: TaskSuggestionQuery) {
    const params = Object.fromEntries(Object.entries(query).filter(([, value]) => value != null && value !== '')) as Record<string, string | number>;
    return firstValueFrom(this.http.get<TaskSuggestions>(`${API_BASE_URL}/tasks/suggestions`, { params, context: new HttpContext().set(BACKGROUND_REQUEST, true) }));
  }
  getSimilar(text: string, mode: 'duplicate' | 'typing') {
    return firstValueFrom(this.http.get<SimilarTask[]>(`${API_BASE_URL}/tasks/similar`, { params: { text, mode }, context: new HttpContext().set(BACKGROUND_REQUEST, true) }));
  }
  addDependency(taskId: EntityId, dependsOnId: EntityId) {
    return firstValueFrom(this.http.post<void>(`${API_BASE_URL}/tasks/${taskId}/dependencies`, { dependsOnId }));
  }
  removeDependency(taskId: EntityId, dependsOnId: EntityId) {
    return firstValueFrom(this.http.delete<void>(`${API_BASE_URL}/tasks/${taskId}/dependencies/${dependsOnId}`));
  }

  createSubtask(taskId: EntityId, payload: CreateSubTaskRequest) {
    return firstValueFrom(this.http.post<TaskIdResponse>(`${API_BASE_URL}/tasks/${taskId}/subtasks`, payload));
  }

  updateSubtask(taskId: EntityId, subtaskId: EntityId, payload: UpdateSubTaskRequest) {
    return firstValueFrom(this.http.put<void>(`${API_BASE_URL}/tasks/${taskId}/subtasks/${subtaskId}`, payload));
  }

  deleteSubtask(taskId: EntityId, subtaskId: EntityId) {
    return firstValueFrom(this.http.delete<void>(`${API_BASE_URL}/tasks/${taskId}/subtasks/${subtaskId}`));
  }
}
