import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig } from '@angular/core';
import { provideRouter } from '@angular/router';

import { AUTH_DATA_SOURCE } from './core/data-sources/auth.datasource';
import { MockAuthDataSource } from './core/data-sources/mock-auth.datasource';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideRouter(routes),
    provideHttpClient(withInterceptors([authInterceptor])),
    // Only pre-fills the sign-in form; every business screen reads from the API.
    { provide: AUTH_DATA_SOURCE, useClass: MockAuthDataSource }
  ]
};