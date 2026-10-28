import { EntityId } from './common-id.model';

export interface TaskActivity {
  commentId?: string | null;
  id: EntityId;
  taskId: EntityId;
  userId?: EntityId;
  actionType?: string;
  oldValue?: string;
  newValue?: string;
  createdAt: Date;
}
