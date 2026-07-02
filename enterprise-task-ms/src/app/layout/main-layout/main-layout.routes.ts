import { Routes } from '@angular/router';
import Aura from '@primeuix/themes/aura';
import { providePrimeNG } from 'primeng/config';

import { DEPARTMENT_DATA_SOURCE } from '../../core/data-sources/department.datasource';
import { INTER_DEPARTMENT_REQUEST_DATA_SOURCE } from '../../core/data-sources/inter-department-request.datasource';
import { MockDepartmentDataSource } from '../../core/data-sources/mock-department.datasource';
import { MockInterDepartmentRequestDataSource } from '../../core/data-sources/mock-inter-department-request.datasource';
import { MockTaskDataSource } from '../../core/data-sources/mock-task.datasource';
import { TASK_DATA_SOURCE } from '../../core/data-sources/task.datasource';
import { adminGuard } from '../../core/guards/admin.guard';
import { authGuard } from '../../core/guards/auth.guard';
import { DepartmentService } from '../../core/services/department.service';
import { InterDepartmentRequestService } from '../../core/services/inter-department-request.service';
import { TaskService } from '../../core/services/task.service';
import { TaskStateStore } from '../../core/services/task-state.store';
import { MainLayoutComponent } from './main-layout.component';

export const mainLayoutRoutes: Routes = [
  {
    path: '',
    canActivate: [authGuard],
    component: MainLayoutComponent,
    providers: [
      providePrimeNG({
        theme: {
          preset: Aura
        }
      }),
      { provide: TASK_DATA_SOURCE, useClass: MockTaskDataSource },
      { provide: DEPARTMENT_DATA_SOURCE, useClass: MockDepartmentDataSource },
      {
        provide: INTER_DEPARTMENT_REQUEST_DATA_SOURCE,
        useClass: MockInterDepartmentRequestDataSource
      },
      TaskStateStore,
      TaskService,
      DepartmentService,
      InterDepartmentRequestService
    ],
    children: [
      {
        path: 'dashboard',
        loadComponent: () =>
          import('../../features/dashboard/dashboard.component').then((m) => m.DashboardComponent)
      },
      {
        path: 'tasks',
        loadComponent: () =>
          import('../../features/task/components/task-board/task-board.component').then(
            (m) => m.TaskBoardComponent
          )
      },
      {
        path: 'projects',
        loadComponent: () =>
          import('../../features/project/project.component').then((m) => m.ProjectComponent)
      },
      {
        path: 'departments',
        loadComponent: () =>
          import('../../features/department/department.component').then((m) => m.DepartmentComponent)
      },
      {
        path: 'inter-department-requests',
        loadComponent: () =>
          import('../../features/inter-department-request/inter-department-request.component').then(
            (m) => m.InterDepartmentRequestComponent
          )
      },
      {
        path: 'admin/users',
        canActivate: [adminGuard],
        loadComponent: () =>
          import('../../features/admin/users/admin-users.component').then(
            (m) => m.AdminUsersComponent
          )
      },
      {
        path: 'admin/departments',
        canActivate: [adminGuard],
        loadComponent: () =>
          import('../../features/admin/departments/admin-departments.component').then(
            (m) => m.AdminDepartmentsComponent
          )
      },
      {
        path: '',
        redirectTo: 'dashboard',
        pathMatch: 'full'
      }
    ]
  }
];
