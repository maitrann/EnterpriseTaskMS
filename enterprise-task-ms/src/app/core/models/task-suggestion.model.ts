import { EntityId } from './common-id.model';

/** A reason comes as a code and a number; suggestionText() words it. */
export interface SuggestionReason { code: string; value: number | null; }
export type TaskRiskLevel = 'unknown' | 'low' | 'medium' | 'high' | 'finished';
export interface TaskRisk { level: TaskRiskLevel; reasons: SuggestionReason[]; }
export interface TaskAtRisk extends TaskRisk { id: EntityId; code: string; title: string; dueDate: string; progress: number; assigneeName: string | null; }

export interface SimilarTask { id: EntityId; code: string; title: string; statusId: number | null; dueDate: string | null; assigneeName: string | null; }

export interface TaskSuggestionQuery {
  taskId?: EntityId | null;
  departmentId?: number | null;
  taskType?: string | null;
  /** yyyy-MM-dd */
  dueDate?: string | null;
  urgencyLevel?: string | null;
  excludeUserId?: EntityId | null;
}
export interface TaskSuggestions {
  /** Null: this reader may not assign, or no usable department is chosen. */
  assignees: { userId: EntityId; name: string; reasons: SuggestionReason[] }[] | null;
  priority: { priorityId: number; reasons: SuggestionReason[] } | null;
}
