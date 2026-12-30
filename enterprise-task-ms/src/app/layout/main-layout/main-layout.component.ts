import { Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { CdkScrollable } from '@angular/cdk/scrolling';
import { NavigationEnd, Router, RouterModule } from '@angular/router';

import { ConfirmDialogComponent } from '../../shared/ui/dialog/confirm-dialog.component';
import { AccountService } from '../../core/services/account.service';
import { ChangePasswordComponent } from '../change-password/change-password.component';
import { HeaderComponent } from '../header/header.component';
import { SidebarComponent } from '../sidebar/sidebar.component';

@Component({
  selector: 'app-main-layout',
  standalone: true,
  imports: [
    CdkScrollable, // a dragged card scrolls the page near its edges
    CommonModule,
    ConfirmDialogComponent,
    ChangePasswordComponent,
    RouterModule,
    HeaderComponent,
    SidebarComponent
  ],
  templateUrl: './main-layout.component.html',
  styleUrl: './main-layout.component.scss'
})
export class MainLayoutComponent {
  /** Only matters on narrow screens, where the menu slides over the page. */
  readonly menuOpen = signal(false);
  readonly accounts = inject(AccountService);

  constructor() {
    inject(Router).events.pipe(takeUntilDestroyed()).subscribe((event) => {
      if (event instanceof NavigationEnd) this.menuOpen.set(false);
    });
  }
}