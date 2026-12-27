import { TestBed } from '@angular/core/testing';
import { describe, expect, it } from 'vitest';

import { TaskCreateModalComponent } from './task-create-modal.component';

describe('TaskCreateModalComponent', () => {
  const setup = () => {
    const fixture = TestBed.createComponent(TaskCreateModalComponent);
    fixture.componentRef.setInput('taskCode', 'Tự động khi lưu');
    fixture.componentRef.setInput('formOptions', {
      taskTypes: [], sources: [], urgencyLevels: [], securityLevels: [], priorities: [], departments: [{ id: 1, label: 'Marketing' }],
      users: [{ id: 'a', label: 'An', role: 'Chuyên viên', departmentId: 2, departmentName: 'Sự kiện' }, { id: 'b', label: 'Bình', role: '', departmentId: 1 }],
      permissions: { canCreate: true, canAssign: true, canClose: true, canReopen: false }
    });
    return fixture;
  };

  it('offers everyone, people of the chosen department first, and keeps people already chosen', () => {
    const component = setup().componentInstance;
    component.updateField('assigneeId', 'a');
    component.updateField('departmentId', 1);

    expect(component.draft().assigneeId).toBe('a');
    expect(component.peopleOptions().map((option) => [option.label, option.description]))
      .toEqual([['Bình', 'Marketing'], ['An', 'Chuyên viên · Sự kiện']]);
  });

  it('says what is missing before the work can go straight to its assignee', () => {
    const fixture = setup();
    const component = fixture.componentInstance;
    component.updateField('title', 'Thiết kế banner');
    component.updateField('assigneeId', 'a');
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('.assign-hint')?.textContent).toContain('loại công việc và hạn xử lý');
    expect(root.querySelector('.hero-strip')?.textContent).toContain('Mới tạo');

    component.updateField('taskType', 'support');
    component.updateField('dueDate', '2027-01-05');
    fixture.detectChanges();
    expect(root.querySelector('.assign-hint')).toBeNull();
    expect(root.querySelector('.hero-strip')?.textContent).toContain('Đã phân công');
  });
});