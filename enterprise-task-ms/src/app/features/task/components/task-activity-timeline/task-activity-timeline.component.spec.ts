import { TestBed } from '@angular/core/testing';

import { TaskActivityTimelineComponent } from './task-activity-timeline.component';

describe('TaskActivityTimelineComponent', () => {
  it('names the person who acted and never shows an account id', () => {
    const fixture = TestBed.createComponent(TaskActivityTimelineComponent);
    fixture.componentInstance.people = [{ id: 'u1', label: 'Vũ Ngọc Anh', role: '', departmentId: 1 }];
    fixture.componentInstance.activities = [
      { id: 'a1', taskId: 't1', userId: 'u1', actionType: 'progress_change', oldValue: '0', newValue: '40', createdAt: new Date() },
      { id: 'a2', taskId: 't1', userId: 'hidden-id', actionType: 'progress_change', createdAt: new Date() }
    ];
    fixture.detectChanges();

    const text = fixture.nativeElement.textContent as string;
    expect(text).toContain('Vũ Ngọc Anh');
    expect(text).toContain('Người khác');
    expect(text).not.toContain('hidden-id');
  });
});