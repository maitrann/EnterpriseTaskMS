import { HttpClient } from '@angular/common/http';
import { Injectable, computed, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL, AUTH_REFRESH_TOKEN_KEY, AUTH_STORAGE_KEY, AUTH_TOKEN_KEY } from '../constants/app.constants';
import { User } from '../models/user.model';

type LoginResponse = {
  accessToken: string;
  expiresAt: string;
  refreshToken: string;
  user: Omit<User, 'createdAt'> & { createdAt: string };
};

@Injectable({ providedIn: 'root' })
export class AuthService {
  readonly user = signal<User | null>(this.restoreUser());
  readonly isLoggedIn = computed(() => !!this.user() && !!localStorage.getItem(AUTH_TOKEN_KEY));

  constructor(
    private readonly router: Router,
    private readonly http: HttpClient
  ) {}

  async login(email: string, password: string) {
    try {
      const response = await firstValueFrom(
        this.http.post<LoginResponse>(`${API_BASE_URL}/auth/login`, { email, password })
      );
      const user = this.normalizeUser(response.user);

      localStorage.setItem(AUTH_TOKEN_KEY, response.accessToken);
      localStorage.setItem(AUTH_REFRESH_TOKEN_KEY, response.refreshToken);
      localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify(user));
      this.user.set(user);
      this.router.navigate(['/dashboard']);

      return { success: true };
    } catch {
      return {
        success: false,
        message: 'Đăng nhập thất bại. Hãy kiểm tra lại thông tin đăng nhập.'
      };
    }
  }

  async logout() {
    const refreshToken = localStorage.getItem(AUTH_REFRESH_TOKEN_KEY);
    if (refreshToken) {
      await firstValueFrom(
        this.http.post(`${API_BASE_URL}/auth/logout`, { refreshToken })
      ).catch(() => undefined);
    }

    localStorage.removeItem(AUTH_TOKEN_KEY);
    localStorage.removeItem(AUTH_REFRESH_TOKEN_KEY);
    localStorage.removeItem(AUTH_STORAGE_KEY);
    this.user.set(null);
    this.router.navigate(['/login']);
  }

  isAuthenticated() {
    return this.isLoggedIn();
  }

  /** The temporary password was replaced: the application opens. */
  passwordChanged() {
    this.setMustChangePassword(false);
    return this.router.navigate(['/dashboard']);
  }

  /** The server refused a request because the password is temporary, for example after a reset while signed in. */
  requirePasswordChange() {
    if (this.user()?.mustChangePassword) return;
    this.setMustChangePassword(true);
    void this.router.navigate(['/first-password']);
  }

  private setMustChangePassword(mustChangePassword: boolean) {
    const user = this.user();
    if (!user) return;
    this.user.set({ ...user, mustChangePassword });
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify(this.user()));
  }

  isAdmin() {
    return this.hasRoleCode('admin') || (this.user()?.role?.toLowerCase() ?? '').includes('admin');
  }

  hasRoleCode(roleCode: string) {
    const roles = this.user()?.role
      ?.split(',')
      .map((role) => role.trim().toLowerCase())
      .filter(Boolean) ?? [];

    return roles.includes(roleCode.toLowerCase());
  }

  private restoreUser(): User | null {
    const raw = localStorage.getItem(AUTH_STORAGE_KEY);

    if (!raw) {
      return null;
    }

    try {
      return this.normalizeUser(JSON.parse(raw) as Omit<User, 'createdAt'> & { createdAt: string });
    } catch {
      localStorage.removeItem(AUTH_STORAGE_KEY);
      localStorage.removeItem(AUTH_TOKEN_KEY);
      return null;
    }
  }

  private normalizeUser(user: Omit<User, 'createdAt'> & { createdAt: string }): User {
    return {
      ...user,
      createdAt: new Date(user.createdAt)
    };
  }
}
