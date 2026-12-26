import { TASK_STATUS_IDS } from '../constants/task-status.constants';
import { Task } from '../models/task.model';

export type TaskDueState = 'normal' | 'warning' | 'overdue';
type DueTask = Pick<Task, 'statusId' | 'dueDate'>;

/** Completed, closed or cancelled. Wider than TASK_TERMINAL_STATUS_IDS, which only lists statuses that lock editing. */
export const isTaskFinished = (task: Pick<Task, 'statusId'>) =>
  task.statusId === TASK_STATUS_IDS.HOAN_THANH || task.statusId === TASK_STATUS_IDS.DONG || task.statusId === TASK_STATUS_IDS.HUY;

/** Same rule as the server dashboard: finished work is never late, and a task is late only after its due day ends. */
export function getTaskDueState(task: DueTask, now = new Date()): TaskDueState {
  if (isTaskFinished(task)) return 'normal';
  if (task.statusId === TASK_STATUS_IDS.QUA_HAN) return 'overdue';
  if (!task.dueDate) return 'normal';

  const due = new Date(task.dueDate);
  const days = Math.round(
    (new Date(due.getFullYear(), due.getMonth(), due.getDate()).getTime() -
      new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime()) / 86_400_000
  );
  return days < 0 ? 'overdue' : days <= 2 ? 'warning' : 'normal';
}

export function getTaskDueLabel(task: DueTask): string {
  if (isTaskFinished(task)) return 'Đã kết thúc';
  return { overdue: 'Trễ hạn', warning: 'Sắp đến hạn', normal: 'Đúng tiến độ' }[getTaskDueState(task)];
}