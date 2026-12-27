export interface TaskReportFigures {
  created: number; completed: number; onTime: number; late: number; noDeadline: number; open: number; overdue: number;
  /** Null when nothing with a deadline was completed. */
  onTimeRate: number | null;
}
export interface TaskReportPeriod { start: string; end: string; created: number; completed: number; }
export interface TaskReportGroup { id: string | null; name: string; departmentName: string | null; figures: TaskReportFigures; }
export interface TaskReport {
  from: string; to: string; today: string; interval: 'week' | 'month';
  totals: TaskReportFigures; trend: TaskReportPeriod[]; departments: TaskReportGroup[]; people: TaskReportGroup[];
}
export interface TaskReportQuery { from: string; to: string; departmentId?: string | null; }