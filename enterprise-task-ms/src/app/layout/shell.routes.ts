import { inject, provideEnvironmentInitializer } from '@angular/core';
import { Routes } from '@angular/router';
import { etmsPreset } from './primeng-preset';
import { PrimeNG } from 'primeng/config';
import { MainLayoutComponent } from './main-layout/main-layout.component';
import { adminGuard } from '../core/guards/admin.guard';
import { reportReaderGuard } from '../core/guards/report-reader.guard';
import { auditReaderGuard } from '../core/guards/audit-reader.guard';

// Theme code loads with the authenticated application, not the login bundle. providePrimeNG() only works at the
// application root: it relies on an app initializer, which never runs for providers of a lazy route.
export const shellRoutes: Routes = [{ path: '', component: MainLayoutComponent,
  providers: [provideEnvironmentInitializer(() => inject(PrimeNG).setConfig({
    theme: { preset: etmsPreset, options: { darkModeSelector: "[data-theme='dark']" } }
  }))],
  children: [

      {
        path: 'dashboard',
        loadComponent: () =>
          import('../features/dashboard/dashboard.component').then((m) => m.DashboardComponent)
      },
      {
        path: 'tasks',
        loadComponent: () =>
          import('../features/task/components/task-board/task-board.component')
            .then(m => m.TaskBoardComponent)
      },
      {
        path: 'task-templates',
        canActivate: [reportReaderGuard],
        loadComponent: () => import('../features/task-template/task-template.component').then((m) => m.TaskTemplateComponent)
      },
      {
        path: 'reports',
        canActivate: [reportReaderGuard],
        loadComponent: () => import('../features/report/report.component').then((m) => m.ReportComponent)
      },
      {
        path: 'projects',
        loadComponent: () =>
          import('../features/project/project.component').then((m) => m.ProjectComponent)
      },
      {
        path: 'departments',
        loadComponent: () =>
          import('../features/department/department.component').then((m) => m.DepartmentComponent)
      },
      {
        path: 'inter-department-requests',
        loadComponent: () =>
          import('../features/inter-department-request/inter-department-request.component')
            .then((m) => m.InterDepartmentRequestComponent)
      },
      {
        path: 'admin/users',
        canActivate: [adminGuard],
        loadComponent: () =>
          import('../features/admin/users/admin-users.component')
            .then((m) => m.AdminUsersComponent)
      },
      {
        path: 'admin/departments',
        canActivate: [adminGuard],
        loadComponent: () =>
          import('../features/admin/departments/admin-departments.component')
            .then((m) => m.AdminDepartmentsComponent)
      },
      {
        path: 'admin/archived-tasks',
        canActivate: [adminGuard],
        loadComponent: () => import('../features/admin/archived-tasks/archived-tasks.component').then((m) => m.ArchivedTasksComponent)
      },
      {
        path: 'admin/audit',
        canActivate: [auditReaderGuard],
        loadComponent: () =>
          import('../features/admin/audit/admin-audit.component')
            .then((m) => m.AdminAuditComponent)
      },
      {
        path: '',
        redirectTo: 'dashboard',
        pathMatch: 'full'
      }
  ]
}];
