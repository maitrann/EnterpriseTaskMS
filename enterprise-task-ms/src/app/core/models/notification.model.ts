/** One notification of the signed-in user (P2-04, GET /api/notifications). Ids are UUID strings. */
export interface AppNotification {
  id: string;
  type: NotificationType;
  title: string;
  referenceType: string | null;
  referenceId: string | null;
  /** Filled only when the reader can still open the task. */
  taskId: string | null;
  taskCode: string | null;
  requestId: string | null;
  actorId: string | null;
  actorName: string | null;
  isRead: boolean;
  readAt: string | null;
  createdAt: string;
}

export type NotificationType =
  | 'task_assigned' | 'task_status_changed' | 'task_comment' | 'task_mention'
  | 'task_due_soon' | 'task_overdue' | 'task_extension_requested' | 'task_extension_reviewed' | 'request_due_soon' | 'request_overdue' | 'inter_request_updated' | 'ai_result';

export interface NotificationPage {
  items: AppNotification[];
  page: number;
  pageSize: number;
  totalItems: number;
  totalPages: number;
}
