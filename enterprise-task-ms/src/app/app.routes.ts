import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';

export const routes: Routes = [
  {
    path: 'login',
    loadComponent: () =>
      import('./features/auth/login.component').then((m) => m.LoginComponent)
  },
  {
    path: 'forgot-password',
    loadComponent: () =>
      import('./features/auth/forgot-password.component').then((m) => m.ForgotPasswordComponent)
  },
  {
    path: '', canActivate: [authGuard],
    loadChildren: () => import('./layout/shell.routes').then(m => m.shellRoutes)
  },
  {
    path: '**',
    redirectTo: ''
  }
];
