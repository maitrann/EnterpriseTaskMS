export interface ListPage<T> { items: T[]; total: number; page: number; pageSize: number; }
export interface TaskListQuery {
  page: number; pageSize: number; search?: string; priorityId?: number; statusIds?: number[];
  departmentId?: number; projectId?: string; assigneeId?: string; tag?: string; due?: 'overdue' | 'soon'; dueFrom?: string; dueTo?: string;
  sort: 'createdAt' | 'updatedAt' | 'dueDate' | 'title' | 'priority' | 'progress'; direction: 'asc' | 'desc';
}
