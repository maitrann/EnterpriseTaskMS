import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { TaskSuggestionQuery, TaskSuggestions } from '../../../../core/models/task-suggestion.model';
import { TaskService } from '../../../../core/services/task.service';
import { TaskSuggestionsComponent } from './task-suggestions.component';

const answer: TaskSuggestions = {
  assignees: [{ userId: 'u1', name: 'An', reasons: [{ code: 'openTasks', value: 0 }, { code: 'sameTypeDone', value: 2 }] }, { userId: 'u2', name: 'Bình', reasons: [{ code: 'openTasks', value: 3 }] }],
  priority: { priorityId: 3, reasons: [{ code: 'daysLeft', value: 1 }] }
};

describe('TaskSuggestionsComponent', () => {
  beforeEach(() => { vi.useFakeTimers(); });
  afterEach(() => { vi.useRealTimers(); });

  const setup = (query: TaskSuggestionQuery, reply: () => Promise<TaskSuggestions> = async () => answer) => {
    const getSuggestions = vi.fn(reply);
    TestBed.configureTestingModule({ imports: [TaskSuggestionsComponent], providers: [{ provide: TaskService, useValue: { getSuggestions } }] });
    const fixture = TestBed.createComponent(TaskSuggestionsComponent);
    const ask = async (next: TaskSuggestionQuery) => {
      fixture.componentRef.setInput('query', next); fixture.detectChanges();
      await vi.advanceTimersByTimeAsync(300); fixture.detectChanges();
    };
    return { fixture, getSuggestions, ask, start: () => ask(query), root: fixture.nativeElement as HTMLElement };
  };

  it('explains each suggestion, marks the current choice and only reports a click', async () => {
    const { fixture, root, start } = setup({ departmentId: 1, dueDate: '2027-01-05' });
    fixture.componentRef.setInput('assigneeId', 'u2');
    const chosen = vi.fn(), priority = vi.fn();
    fixture.componentInstance.assignee.subscribe(chosen); fixture.componentInstance.priority.subscribe(priority);
    await start();
    const rows = [...root.querySelectorAll('li')].map((row) => row.textContent!.replace(/\s+/g, ' ').trim());
    expect(rows[0]).toContain('Đang không có việc nào · Đã xong 2 việc cùng loại');
    expect(rows[1]).toContain('Đang chọn');
    expect(rows[2]).toContain('CaoCòn 1 ngày');
    root.querySelector<HTMLButtonElement>('[aria-label="Chọn An"]')!.click();
    root.querySelector<HTMLButtonElement>('[aria-label="Đặt ưu tiên Cao"]')!.click();
    expect(chosen).toHaveBeenCalledWith('u1'); expect(priority).toHaveBeenCalledWith(3);
  });

  it('asks nothing for an empty form or an unchanged question, and once after quick changes', async () => {
    const { fixture, getSuggestions, ask, start, root } = setup({ departmentId: null, dueDate: '' });
    await start();
    expect(getSuggestions).not.toHaveBeenCalled();
    expect(root.textContent).toContain('Chọn phòng ban phụ trách');
    fixture.componentRef.setInput('query', { departmentId: 1 }); fixture.detectChanges();
    await ask({ departmentId: 2 });
    await ask({ departmentId: 2 });
    expect(getSuggestions.mock.calls).toEqual([[{ departmentId: 2 }]]);
  });

  it('ignores an answer to an older question, and a failure does not block the form', async () => {
    const replies: Array<(value: TaskSuggestions) => void> = [];
    const { root, ask, getSuggestions, fixture } = setup({}, () => new Promise((resolve) => replies.push(resolve)));
    await ask({ departmentId: 1 }); await ask({ departmentId: 2 });
    replies[1]({ ...answer, assignees: [answer.assignees![1]] }); await vi.advanceTimersByTimeAsync(0);
    replies[0](answer); await vi.advanceTimersByTimeAsync(0); fixture.detectChanges();
    expect(root.textContent).toContain('Bình'); expect(root.textContent).not.toContain('An ');
    getSuggestions.mockResolvedValueOnce({ assignees: null, priority: null });
    await ask({ departmentId: 9 });
    expect(root.textContent).toContain('Bạn không phụ trách phòng ban này');
    getSuggestions.mockRejectedValueOnce(new Error('offline'));
    await ask({ departmentId: 3 });
    expect(root.querySelector('[role=status]')!.textContent).toContain('Bạn vẫn điền và lưu bình thường');
  });
});
