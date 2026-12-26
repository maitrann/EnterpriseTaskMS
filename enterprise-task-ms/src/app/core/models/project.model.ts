import { BigIntId, EntityId } from './common-id.model';
export interface Project { id: EntityId; code?: string; name: string; description?: string; departmentId?: BigIntId; ownerId?: EntityId; startDate?: Date; endDate?: Date; status?: 'planning' | 'active' | 'on_hold' | 'completed' | 'cancelled' | string; createdBy?: EntityId; createdAt: Date; updatedAt?: Date;
  /** Counted by the server over every task of the project the reader may open. */
  taskCount: number; activeTasks: number; completedTasks: number; overdueTasks: number;
  /** Average progress without cancelled tasks; null when there is nothing to measure. */
  progress: number | null; }
export interface ProjectMember { projectId: EntityId; userId: EntityId; role?: string; joinedAt: Date; }
