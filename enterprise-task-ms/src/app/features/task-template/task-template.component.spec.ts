import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ProjectService } from '../../core/services/project.service';
import { TaskService } from '../../core/services/task.service';
import { TaskTemplate, TaskTemplateService, repeatLabel } from '../../core/services/task-template.service';
import { TaskTemplateComponent } from './task-template.component';

const template: TaskTemplate = {
  id: 't', name: 'Báo cáo tháng', departmentId: 4, departmentName: 'Marketing', canManage: true, content: { title: 'Báo cáo {tháng}', assigneeId: 'gone', dueInDays: 0, tags: ['Định kỳ'] },
  suggested: { title: 'Báo cáo 01/2027', startDate: '2027-01-01', dueDate: '2027-01-01' }, repeatKind: 'monthly', repeatDay: 31, nextRun: '2027-02-28', savedByName: 'Minh Quân', lastRun: { date: '2027-01-31', failed: true, taskId: null }
};

describe('TaskTemplateComponent', () => {
  const service = { list: vi.fn(), save: vi.fn(), delete: vi.fn() };
  const setup = async () => {
    TestBed.configureTestingModule({ imports: [TaskTemplateComponent], providers: [provideRouter([]),
      { provide: TaskTemplateService, useValue: service }, { provide: ProjectService, useValue: { getProjectOptions: () => [] } },
      { provide: TaskService, useValue: { formOptions: signal({ taskTypes: [], priorities: [], urgencyLevels: [], users: [{ id: 'a', label: 'An', role: '', departmentId: 4 }], departments: [{ id: 4, label: 'Marketing' }], permissions: { canAssign: true } }) } }] });
    const fixture = TestBed.createComponent(TaskTemplateComponent);
    await vi.waitFor(() => expect(fixture.componentInstance.loading()).toBe(false));
    fixture.detectChanges();
    return fixture;
  };
  beforeEach(() => { vi.resetAllMocks(); service.list.mockResolvedValue([template]); });

  it('shows the schedule, the next day and a day that failed', async () => {
    const text = ((await setup()).nativeElement as HTMLElement).textContent!;
    for (const part of ['Ngày 31 hằng tháng', '28/02/2027', 'Kỳ 31/01/2027 không tạo được việc', 'Trong ngày', 'Người không còn hoạt động']) expect(text).toContain(part);
  });

  it('saves what was typed, and explains a refusal without losing it', async () => {
    const component = (await setup()).componentInstance;
    component.open();
    expect(component.draft()?.departmentId).toBe(4);
    component.set('name', ' Họp tuần '); component.set('title', 'Họp'); component.addToken('{tuần}'); component.set('tags', 'Họp, , Họp,Nội bộ');
    component.setNumber('dueInDays', ''); component.setKind('weekly'); component.set('repeatDay', 5);
    expect(component.missing()).toContain('số ngày làm');
    service.save.mockRejectedValueOnce(new HttpErrorResponse({ status: 409 }));
    await component.save();
    expect(component.saveError()).toContain('không còn dùng được');
    expect(component.draft()?.title).toBe('Họp {tuần}');
    await component.save();
    expect(service.save).toHaveBeenLastCalledWith(null, expect.objectContaining({ name: 'Họp tuần', repeatKind: 'weekly', repeatDay: 5, content: expect.objectContaining({ title: 'Họp {tuần}', tags: ['Họp', 'Nội bộ'], dueInDays: null }) }));
    expect(component.draft()).toBeNull();
  });

  it('deletes only on the second click', async () => {
    const component = (await setup()).componentInstance;
    await component.remove(template);
    expect(service.delete).not.toHaveBeenCalled();
    await component.remove(template);
    expect(service.delete).toHaveBeenCalledWith('t');
    expect(component.templates()).toEqual([]);
  });

  it('names schedules', () => {
    expect([repeatLabel('weekly', 7), repeatLabel('monthly', 1), repeatLabel(null, null)]).toEqual(['Chủ nhật hằng tuần', 'Ngày 1 hằng tháng', 'Không lặp lại']);
  });
});
