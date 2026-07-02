import { Routes } from '@angular/router';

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
    path: '',
    loadChildren: () =>
      import('./layout/main-layout/main-layout.routes').then((m) => m.mainLayoutRoutes)
  },
  {
    path: '**',
    redirectTo: ''
  }
];
