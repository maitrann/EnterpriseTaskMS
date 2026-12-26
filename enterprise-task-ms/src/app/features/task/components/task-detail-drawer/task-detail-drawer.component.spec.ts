import { AttachmentService } from '../../../../core/services/attachment.service';
import { TaskApiClient } from '../../../../core/services/task-api.client';
import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { TaskDetailDrawerComponent } from './task-detail-drawer.component';
import { TaskService, TaskActionResult } from '../../../../core/services/task.service';
import { AuthService } from '../../../../core/services/auth.service';
import { Task } from '../../../../core/models/task.model';

const task:Task={id:'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',code:'CV',title:'Kiểm tra tiến độ',statusId:3,progress:37,canUpdate:true,canEdit:true,canReviewExtension:true,createdAt:new Date(),subtaskProgressAutoSync:false,parentCompletionSuggested:false};
describe('TaskDetailDrawer authoritative subtask state',()=>{
  const setProgressMode=vi.fn();
  beforeEach(()=>{
    vi.resetAllMocks();
    TestBed.configureTestingModule({imports:[TaskDetailDrawerComponent],providers:[
      {provide:TaskService,useValue:{busy:signal(false),setProgressMode,getActivitiesByTaskId:()=>[],getSubtasksByTaskId:()=>[{id:'child',taskId:task.id,title:'Đã xong',progress:100,done:true,createdAt:1,order:1}]}},
      {provide:AttachmentService,useValue:{list:async()=>({items:[],total:0,page:1,pageSize:25,canUpload:false,canDelete:false,maxBytes:10485760,allowedExtensions:['.txt']})}},
      {provide:TaskApiClient,useValue:{getComments:async()=>({items:[],total:0,page:1,pageSize:25,canWrite:false,canWriteInternal:false})}},
      {provide:AuthService,useValue:{isAdmin:()=>false,user:()=>({id:'me'})}}
    ]});
  });
  const all={canCreate:true,canAssign:true,canClose:true,canReopen:true};
  function setup(changes:Partial<Task>={},permissions=all){
    const fixture=TestBed.createComponent(TaskDetailDrawerComponent);
    fixture.componentRef.setInput('formOptions',{taskTypes:[],departments:[],users:[],priorities:[],urgencyLevels:[],securityLevels:[],sources:[],permissions});
    fixture.componentRef.setInput('task',{...task,...changes});
    fixture.detectChanges();return fixture;
  }
  it('shows server progress/suggestion rather than deriving them from browser checklist rows',()=>{
    const fixture=setup();const drawer=fixture.componentInstance;
    expect(drawer.progress()).toBe(37);expect(drawer.parentCompletionSuggested()).toBe(false);
    expect(fixture.nativeElement.querySelector('.subtask-hint')).toBeNull();
    expect(fixture.nativeElement.textContent).toContain('Cập nhật thủ công');
  });
  it('waits for the mode API result then displays the refreshed review suggestion with accents',async()=>{
    const fixture=setup();const drawer=fixture.componentInstance;
    let finish!:(result:TaskActionResult)=>void;
    setProgressMode.mockReturnValue(new Promise(resolve=>finish=resolve));
    const pending=drawer.setProgressMode(true);
    expect(drawer.progress()).toBe(37);
    finish({success:true,task:{...task,progress:100,subtaskProgressAutoSync:true,parentCompletionSuggested:true}});
    await pending;fixture.detectChanges();
    expect(drawer.progress()).toBe(100);expect(drawer.canSubmitReview()).toBe(true);
    expect(fixture.nativeElement.querySelector('.subtask-hint').textContent).toContain('Gửi chờ phê duyệt');
  });
  const boxes=(root:HTMLElement)=>[...root.querySelectorAll('.action-box strong')].map(item=>item.textContent);
  const request={id:'r',requestedDueDate:new Date(),reason:'Chờ thiết bị',status:'pending' as const,requestedAt:new Date()};
  it('offers a reader without update permission no action the server would refuse, but still names the people',()=>{
    const root=setup({canUpdate:false,canEdit:false,canReviewExtension:false,assigneeId:'u1',people:[{id:'u1',label:'Phạm Hoàng Mai',role:'',departmentId:1}]},
      {canCreate:false,canAssign:false,canClose:false,canReopen:false}).nativeElement as HTMLElement;
    expect(boxes(root)).toEqual([]);
    expect(root.querySelector('.add-subtask')).toBeNull();expect(root.querySelector('.subtask-delete')).toBeNull();
    expect(root.querySelector('.overview-grid')!.textContent).toContain('Phạm Hoàng Mai');
  });
  it('lets an employee ask for more time, but not approve it, hand the task over or confirm completion',()=>{
    const fixture=setup({statusId:5,canReviewExtension:false,assigneeId:'other',extensionRequests:[request]},{canCreate:true,canAssign:false,canClose:false,canReopen:false});
    const root=fixture.nativeElement as HTMLElement;
    expect(boxes(root)).toEqual(['Tiếp nhận','Gia hạn','Kết thúc','Tái sử dụng']);
    expect(root.querySelector('.extension-review')!.textContent).toContain('Chờ thiết bị');
    expect(root.querySelector('.extension-review button')).toBeNull();
    expect(fixture.componentInstance.canConfirmCompletion()).toBe(false);
    // Adding a checklist item for the main assignee would need the assign permission.
    expect(fixture.componentInstance.newSubtaskAssigneeId()).toBeNull();
  });
});