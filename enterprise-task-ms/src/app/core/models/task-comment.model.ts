export interface TaskCommentUser { id: string; name: string | null; }
export interface TaskComment {
  id: string;
  taskId: string;
  authorId: string | null;
  authorName: string | null;
  content: string;
  createdAt: string;
  isInternal: boolean;
  parentCommentId: string | null;
  mentionedUsers: TaskCommentUser[];
}
export interface TaskCommentPage {
  items: TaskComment[]; total: number; page: number; pageSize: number;
  canWrite: boolean; canWriteInternal: boolean;
}
