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
  editedAt: string | null;
  /** Kept without its text, because someone replied to it. */
  isDeleted: boolean;
  canEdit: boolean;
  canDelete: boolean;
}
export interface TaskCommentPage {
  items: TaskComment[]; total: number; page: number; pageSize: number;
  canWrite: boolean; canWriteInternal: boolean;
}
