import { CommonModule } from '@angular/common';
import { Component, ElementRef, HostListener, computed, inject, input, output, signal } from '@angular/core';
import { Router, RouterModule } from '@angular/router';

import { primaryRoleLabel } from '../../core/constants/role.constants';
import { AccountService } from '../../core/services/account.service';
import { AuthService } from '../../core/services/auth.service';
import { ThemeService } from '../../core/services/theme.service';
import { initials } from '../../core/utils/mention';
import { NotificationBellComponent } from '../notification-bell/notification-bell.component';

@Component({
  selector: 'app-header',
  standalone: true,
  imports: [CommonModule, RouterModule, NotificationBellComponent],
  templateUrl: './header.component.html',
  styleUrl: './header.component.scss'
})
export class HeaderComponent {
  private readonly authService = inject(AuthService);
  private readonly accounts = inject(AccountService);
  private readonly router = inject(Router);
  private readonly themeService = inject(ThemeService);
  private readonly elementRef = inject(ElementRef<HTMLElement>);

  readonly menuOpen = input(false);
  readonly menuToggle = output<void>();
  readonly isUserMenuOpen = signal(false);
  readonly themeMode = this.themeService.mode;

  readonly userProfile = computed(() => {
    const user = this.authService.user();
    const displayName = user?.fullName || user?.username || 'Người dùng';
    return {
      name: displayName,
      role: primaryRoleLabel(user?.role),
      initials: initials(displayName)
    };
  });

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: Event) {
    if (!this.elementRef.nativeElement.contains(event.target as Node)) {
      this.isUserMenuOpen.set(false);
    }
  }

  toggleTheme() {
    this.themeService.toggleTheme();
  }

  toggleUserMenu() {
    this.isUserMenuOpen.update((value) => !value);
  }

  searchTasks(event: Event, input: HTMLInputElement) {
    event.preventDefault();
    const search = input.value.trim();
    if (!search) return;
    // A global search starts clean: old board filters must not hide matches.
    void this.router.navigate(['/tasks'], { queryParams: { search, view: 'all' } });
    input.value = '';
    input.blur();
  }

  changePassword() {
    this.isUserMenuOpen.set(false);
    this.accounts.changingPassword.set(true);
  }

  logout() {
    this.isUserMenuOpen.set(false);
    this.authService.logout();
  }
}
