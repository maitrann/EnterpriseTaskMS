import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';

export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!auth.isAuthenticated()) {
    router.navigate(['/login']);
    return false;
  }

  return auth.user()?.mustChangePassword ? router.createUrlTree(['/first-password']) : true;
};

/** Only for people who still have a temporary password. */
export const firstPasswordGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  if (!auth.isAuthenticated()) return inject(Router).createUrlTree(['/login']);
  return auth.user()?.mustChangePassword ? true : inject(Router).createUrlTree(['/dashboard']);
};