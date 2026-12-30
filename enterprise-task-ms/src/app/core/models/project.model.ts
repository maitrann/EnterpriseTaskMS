import { BigIntId, EntityId } from './common-id.model';
export interface Project { id: EntityId; code?: string; name: string; description?: string; departmentId?: BigIntId; ownerId?: EntityId; startDate?: Date; endDate?: Date; status?: 'planning' | 'active' | 'on_hold' | 'completed' | 'cancelled' | string; createdBy?: EntityId; createdAt: Date; updatedAt?: Date;
  /** Counted by the server over every task of the project the reader may open. */
  taskCount: number; activeTasks: number; completedTasks: number; overdueTasks: number;
  /** Average progress without cancelled tasks; null when there is nothing to measure. */
  progress: number | null;
  ownerName?: string | null; members: { id: EntityId; name: string }[]; canEdit: boolean;
  /** Sent back when saving, so nobody overwrites a change they have not seen. */
  revision: string; }
export const PROJECT_STATUS_LABELS: Record<string, string> = { planning: 'Lập kế hoạch', active: 'Đang thực hiện', on_hold: 'Tạm dừng', completed: 'Hoàn thành', cancelled: 'Đã hủy' };
export const isProjectEnded = (status?: string) => status === 'completed' || status === 'cancelled';
export interface SaveProject { code: string | null; name: string; description: string | null; departmentId: BigIntId; ownerId: EntityId | null; startDate: string | null; endDate: string | null;
  status: string; memberIds: EntityId[]; expectedRevision: string | null; }
export interface ProjectMember { projectId: EntityId; userId: EntityId; role?: string; joinedAt: Date; }
