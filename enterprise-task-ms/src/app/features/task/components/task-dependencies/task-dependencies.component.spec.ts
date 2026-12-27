import { TestBed } from '@angular/core/testing';
import { describe, expect, it, vi } from 'vitest';

import { Task, TaskDependencies } from '../../../../core/models/task.model';
import { TaskService } from '../../../../core/services/task.service';
import { TaskDependenciesComponent } from './task-dependencies.component';

const task: Task = { id: 'a', code: 'CV-1', title: 'Việc A', statusId: 3, progress: 0, createdAt: new Date(), dueDate: new Date(2026, 11, 28) };
const later = { id: 'b', code: 'CV-2', title: 'Việc B', statusId: 3, dueDate: '2026-12-30', finished: false };

describe('TaskDependenciesComponent', () => {
  const setup = async (links: Partial<TaskDependencies>) => {
    const getPage = vi.fn().mockResolvedValue({ items: [task, { ...task, id: 'b' }, { ...task, id: 'c', title: 'Việc C' }, { ...task, id: 'd', statusId: 5 }], total: 4 });
    const service = { getDependencies: vi.fn().mockResolvedValue({ waitsFor: [], blocks: [], hiddenUnfinished: 0, canChange: false, ...links }), getPage };
    TestBed.configureTestingModule({ imports: [TaskDependenciesComponent], providers: [{ provide: TaskService, useValue: service }] });
    const fixture = TestBed.createComponent(TaskDependenciesComponent);
    fixture.componentRef.setInput('task', task);
    fixture.detectChanges();
    await vi.waitFor(() => expect(fixture.componentInstance.links()).not.toBeNull());
    fixture.detectChanges();
    return { fixture, root: fixture.nativeElement as HTMLElement };
  };

  it('counts hidden work, warns about a later deadline and offers no change to a reader', async () => {
    const { root } = await setup({ waitsFor: [later], hiddenUnfinished: 2 });
    expect(root.textContent).toContain('2 việc khác chưa xong mà bạn không có quyền xem');
    expect(root.querySelector('.later')).not.toBeNull();
    expect(root.querySelector('.remove')).toBeNull();
    expect(root.querySelector('input')).toBeNull();
  });

  it('suggests only unfinished work that is not linked yet', async () => {
    const { fixture, root } = await setup({ waitsFor: [later], canChange: true });
    const added = vi.fn(); fixture.componentInstance.add.subscribe(added);
    fixture.componentInstance.onSearch('Việc');
    await vi.waitFor(() => expect(fixture.componentInstance.found()).toHaveLength(1));
    fixture.detectChanges();
    (root.querySelector('.found button') as HTMLButtonElement).click();
    expect(added).toHaveBeenCalledWith('c');
  });
});