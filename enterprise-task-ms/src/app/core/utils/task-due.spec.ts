import { describe, expect, it } from 'vitest';
import { getTaskDueLabel, getTaskDueState } from './task-due';

const now = new Date(2026, 11, 26, 15);
const due = (day: number) => new Date(2026, 11, day);

describe('task due state', () => {
  it('never reports finished work as late', () => {
    for (const statusId of [5, 6, 8]) {
      expect(getTaskDueState({ statusId, dueDate: due(1) }, now)).toBe('normal');
      expect(getTaskDueLabel({ statusId, dueDate: due(1) })).toBe('Đã kết thúc');
    }
  });

  it('counts whole days: due today is a warning, yesterday is late', () => {
    expect(getTaskDueState({ statusId: 3, dueDate: due(25) }, now)).toBe('overdue');
    expect(getTaskDueState({ statusId: 3, dueDate: due(26) }, now)).toBe('warning');
    expect(getTaskDueState({ statusId: 3, dueDate: due(28) }, now)).toBe('warning');
    expect(getTaskDueState({ statusId: 3, dueDate: due(29) }, now)).toBe('normal');
    expect(getTaskDueState({ statusId: 3 }, now)).toBe('normal');
  });
});