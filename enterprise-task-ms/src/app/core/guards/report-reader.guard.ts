import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from '../services/auth.service';

/** Usability only: the API refuses reports to anyone else (DepartmentDataReader policy). */
export const canReadReports = (auth: AuthService): boolean =>
  auth.isAdmin() || auth.hasRoleCode('director') || auth.hasRoleCode('manager');

export const reportReaderGuard: CanActivateFn = () =>
  canReadReports(inject(AuthService)) || inject(Router).createUrlTree(['/dashboard']);