import { HttpErrorResponse, provideHttpClient, withInterceptors, HttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, provideRouter } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { API_BASE_URL, AUTH_STORAGE_KEY, AUTH_TOKEN_KEY } from '../constants/app.constants';
import { authInterceptor } from '../interceptors/auth.interceptor';
import { AuthService } from '../services/auth.service';
import { authGuard, firstPasswordGuard } from './auth.guard';

describe('Temporary passwords', () => {
  const start = (mustChangePassword: boolean) => {
    localStorage.setItem(AUTH_TOKEN_KEY, 'token');
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ id: 'u', username: 'u', isActive: true, createdAt: '2026-12-31', mustChangePassword }));
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()] });
  };
  const visit = (guard: typeof authGuard) => String(TestBed.runInInjectionContext(() => guard({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot)));
  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  it('keeps everything else closed until the password is replaced', () => {
    start(true);
    expect([visit(authGuard), visit(firstPasswordGuard)]).toEqual(['/first-password', 'true']);
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    void TestBed.inject(AuthService).passwordChanged();
    expect([visit(authGuard), visit(firstPasswordGuard)]).toEqual(['true', '/dashboard']);
    expect(JSON.parse(localStorage.getItem(AUTH_STORAGE_KEY)!).mustChangePassword).toBe(false);
  });

  it('leads there when an administrator resets the password during a session', () => {
    start(false);
    const go = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true), failed = vi.fn();
    TestBed.inject(HttpClient).get(`${API_BASE_URL}/tasks`).subscribe({ error: failed });
    TestBed.inject(HttpTestingController).expectOne(`${API_BASE_URL}/tasks`).flush({ type: 'account:MustChangePassword' }, { status: 403, statusText: 'Forbidden' });
    expect(go).toHaveBeenCalledWith(['/first-password']);
    expect(failed.mock.calls[0][0]).toBeInstanceOf(HttpErrorResponse);
    expect(visit(authGuard)).toBe('/first-password');
  });
});
