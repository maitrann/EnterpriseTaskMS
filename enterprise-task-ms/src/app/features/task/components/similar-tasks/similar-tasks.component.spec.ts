import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { SimilarTask } from '../../../../core/models/task-suggestion.model';
import { TaskService } from '../../../../core/services/task.service';
import { SimilarTasksComponent } from './similar-tasks.component';

const found: SimilarTask = { id: 'a', code: 'CV-1', title: 'Báo cáo tuần', statusId: 3, dueDate: null, assigneeName: null };

describe('SimilarTasksComponent', () => {
  beforeEach(() => { vi.useFakeTimers(); });
  afterEach(() => { vi.useRealTimers(); });

  const setup = (mode: 'duplicate' | 'typing') => {
    const getSimilar = vi.fn().mockResolvedValue([found]);
    TestBed.configureTestingModule({ imports: [SimilarTasksComponent], providers: [{ provide: TaskService, useValue: { getSimilar } }] });
    const fixture = TestBed.createComponent(SimilarTasksComponent);
    fixture.componentRef.setInput('mode', mode);
    const type = async (text: string) => {
      fixture.componentRef.setInput('text', text); fixture.detectChanges();
      await vi.advanceTimersByTimeAsync(400); fixture.detectChanges();
    };
    return { fixture, getSimilar, type, root: fixture.nativeElement as HTMLElement };
  };

  it('points to open work with the same title in a new tab, and stays quiet for one word', async () => {
    const { type, getSimilar, root } = setup('duplicate');
    await type('Báo');
    expect(getSimilar).not.toHaveBeenCalled();
    await type('Báo  cáo tuần ');
    expect(getSimilar.mock.calls).toEqual([['Báo cáo tuần', 'duplicate']]);
    expect(root.querySelector('a')!.getAttribute('href')).toBe('/tasks?taskId=a');
    expect(root.querySelector('a')!.target).toBe('_blank');
    await type('Báo cáo tuần'); // only spaces changed
    expect(getSimilar).toHaveBeenCalledTimes(1);
  });

  it('opens what a search may have meant, drops old answers and hides a failure', async () => {
    const { fixture, type, getSimilar, root } = setup('typing');
    const opened = vi.fn(); fixture.componentInstance.open.subscribe(opened);
    await type('bao cso');
    root.querySelector('button')!.click();
    expect(opened).toHaveBeenCalledWith('a');
    getSimilar.mockRejectedValueOnce(new Error('offline'));
    await type('ngan sach');
    expect(root.querySelector('.similar')).toBeNull();
  });
});
