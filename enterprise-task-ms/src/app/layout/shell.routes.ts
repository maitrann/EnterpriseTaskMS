import { Routes } from '@angular/router';
import Aura from '@primeuix/themes/aura';
import { providePrimeNG } from 'primeng/config';
import { MainLayoutComponent } from './main-layout/main-layout.component';
import { adminGuard } from '../core/guards/admin.guard';
import { auditReaderGuard } from '../core/guards/audit-reader.guard';

// Theme code loads with the authenticated application, not the login bundle.
export const shellRoutes: Routes = [{ path: '', component: MainLayoutComponent,
  providers: [providePrimeNG({ theme: { preset: Aura } })],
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
