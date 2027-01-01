import { TestBed } from '@angular/core/testing';
import { describe, expect, it, vi } from 'vitest';

import { Task } from '../../../../core/models/task.model';
import { TaskRisk } from '../../../../core/models/task-suggestion.model';
import { TaskService } from '../../../../core/services/task.service';
import { TaskRiskComponent } from './task-risk.component';

const task: Task = { id: 'a', code: 'CV-1', title: 'Việc A', statusId: 3, progress: 0, createdAt: new Date() };

describe('TaskRiskComponent', () => {
  const setup = (getRisk: () => Promise<TaskRisk>) => {
    const mock = vi.fn(getRisk);
    TestBed.configureTestingModule({ imports: [TaskRiskComponent], providers: [{ provide: TaskService, useValue: { getRisk: mock } }] });
    const fixture = TestBed.createComponent(TaskRiskComponent);
    fixture.componentRef.setInput('task', task);
    const settle = async () => { fixture.detectChanges(); await new Promise((done) => setTimeout(done)); fixture.detectChanges(); };
    return { fixture, mock, settle, root: fixture.nativeElement as HTMLElement };
  };

  it('words the level and the reasons, and leaves out a reason it does not know', async () => {
    const { root, settle } = setup(async () => ({ level: 'high', reasons: [{ code: 'dueSoon', value: 0 }, { code: 'blocked', value: 2 }, { code: 'future', value: 1 }] }));
    await settle();
    expect(root.querySelector('strong')!.textContent).toContain('Nguy cơ trễ cao');
    expect([...root.querySelectorAll('li')].map((item) => item.textContent)).toEqual(['Hạn là hôm nay', 'Còn phải chờ 2 việc khác']);
  });

  it('shows nothing for finished work', async () => {
    const { root, settle } = setup(async () => ({ level: 'finished', reasons: [] }));
    await settle();
    expect(root.textContent!.trim()).toBe('');
  });

  it('asks again after the task changed, and offers a retry when that fails', async () => {
    let fail = false;
    const { fixture, mock, root, settle } = setup(async () => { if (fail) throw new Error('offline'); return { level: 'low', reasons: [] }; });
    await settle();
    fail = true;
    fixture.componentRef.setInput('task', { ...task, progress: 50 });
    await settle();
    expect(mock).toHaveBeenCalledTimes(2);
    expect(root.querySelector('.risk')).toBeNull();
    fail = false;
    root.querySelector<HTMLButtonElement>('[role=alert] button')!.click();
    await settle();
    expect(root.textContent).toContain('Chưa thấy dấu hiệu trễ');
  });
});
