import { Component, inject } from '@angular/core';

import { AuthService } from '../../core/services/auth.service';
import { ChangePasswordComponent } from '../../layout/change-password/change-password.component';
import { ConfirmDialogComponent } from '../../shared/ui/dialog/confirm-dialog.component';

/** Stands between signing in with a temporary password and the application. */
@Component({
  selector: 'app-first-password',
  imports: [ChangePasswordComponent, ConfirmDialogComponent],
  template: `<app-change-password [first]="true" (changed)="auth.passwordChanged()" (left)="auth.logout()" /><app-confirm-dialog />`
})
export class FirstPasswordComponent { readonly auth = inject(AuthService); }
