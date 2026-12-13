import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from '../services/auth.service';

/**
 * P2-03: the system audit screen is for admins and department managers. This guard is usability
 * only; the API enforces the same rule (AuditReader policy + SQL department scope).
 */
export const canReadAuditLog = (auth: AuthService): boolean => auth.isAdmin() || auth.hasRoleCode('manager');

export const auditReaderGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  if (canReadAuditLog(auth)) return true;
  inject(Router).navigate(['/dashboard']);
  return false;
};
