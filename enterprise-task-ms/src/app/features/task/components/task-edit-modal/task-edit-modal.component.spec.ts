import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { Task } from '../../../../core/models/task.model';
import { TaskEditModalComponent } from './task-edit-modal.component';

describe('TaskEditModal save feedback', () => {
  const task: Task = { id: 'id', code: 'CV', title: 'Công việc', assigneeId: 'user', statusId: 1,
    progress: 0, createdAt: new Date(), attachmentNames: ['Tệp.pdf'], processingNotes: ['Ghi chú'] };
  beforeEach(() => TestBed.configureTestingModule({ imports: [TaskEditModalComponent] }));

  it('revalidates the mutable draft instead of caching an old ngModel result', () => {
    const component = TestBed.createComponent(TaskEditModalComponent).componentInstance;
    component.task = task;
    expect(component.validationMessage()).toBe('');
    component.task.title = '  ';
    expect(component.validationMessage()).toBe('Tên công việc không được để trống.');
    const emit = vi.spyOn(component.save, 'emit'); component.saveTask();
    expect(emit).not.toHaveBeenCalled();
  });

  it('renders saving/error text with correct accents and disables duplicate save', async () => {
    const fixture = TestBed.createComponent(TaskEditModalComponent);
    fixture.componentRef.setInput('task', task);
    fixture.componentRef.setInput('formOptions', { taskTypes: [], users: [], departments: [], sources: [], urgencyLevels: [], securityLevels: [], priorities: [],permissions:{canCreate:true,canAssign:true,canClose:true,canReopen:true} });
    fixture.componentRef.setInput('saving', true);
    fixture.componentRef.setInput('saveError', 'Không thể lưu thay đổi.');
    fixture.detectChanges(); await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    const save = root.querySelector('.ui-button-primary') as HTMLButtonElement;
    expect(save.disabled).toBe(true); expect(save.textContent).toContain('Đang lưu...');
    expect(root.querySelector('[role="alert"]')?.textContent).toBe('Không thể lưu thay đổi.');
    const emit = vi.spyOn(fixture.componentInstance.save, 'emit'); fixture.componentInstance.saveTask();
    expect(emit).not.toHaveBeenCalled();
    expect(root.querySelector('#task-attachment')).toBeNull();
    expect(root.querySelector('#task-note')).toBeNull();
  });

  it.each([[true, false], [false, true]])('deadline right %s: field locked %s', async (canChangeDeadline, locked) => {
    const fixture = TestBed.createComponent(TaskEditModalComponent);
    fixture.componentRef.setInput('task', { ...task, canChangeDeadline });
    fixture.componentRef.setInput('formOptions', { taskTypes: [], users: [], departments: [], sources: [], urgencyLevels: [], securityLevels: [], priorities: [], permissions: { canCreate: true, canAssign: false, canClose: false, canReopen: false } });
    fixture.detectChanges(); await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    expect((root.querySelector('#task-due-date') as HTMLInputElement).disabled).toBe(locked);
    expect(root.textContent!.includes('gửi yêu cầu gia hạn')).toBe(locked);
  });
});