export interface DashboardTaskMetrics {
  total: number; open: number; completed: number; cancelled: number;
  overdue: number; dueSoon: number; onTrack: number;
}

export interface DashboardSpotlightTask {
  id: string; code: string; title: string; description: string | null;
  priorityId: number | null; progress: number; dueDate: string | null; isOverdue: boolean;
}

/** Computed by the server over every task the signed-in user may read. */
export interface DashboardSummary {
  today: string;
  tasks: DashboardTaskMetrics;
  spotlight: DashboardSpotlightTask[];
}