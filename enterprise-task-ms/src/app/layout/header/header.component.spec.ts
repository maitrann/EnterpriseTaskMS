import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AccountService } from '../../core/services/account.service';
import { AuthService } from '../../core/services/auth.service';
import { ThemeService } from '../../core/services/theme.service';
import { HeaderComponent } from './header.component';

describe('Header search', () => {
  const navigate = vi.fn();
  beforeEach(() => {
    navigate.mockReset();
    TestBed.configureTestingModule({ imports: [HeaderComponent], providers: [
      { provide: Router, useValue: { navigate } },
      { provide: AuthService, useValue: { user: signal(null), logout: vi.fn() } },
      { provide: AccountService, useValue: {} },
      { provide: ThemeService, useValue: { mode: signal('light'), toggleTheme: vi.fn() } }
    ] }).overrideComponent(HeaderComponent, { set: { template: '', imports: [] } });
  });

  it('opens the board on every status with only the search applied, and ignores blanks', () => {
    const header = TestBed.createComponent(HeaderComponent).componentInstance;
    const input = document.createElement('input');
    const submit = () => header.searchTasks(new Event('submit', { cancelable: true }), input);
    input.value = '   '; submit();
    expect(navigate).not.toHaveBeenCalled();
    input.value = '  switch tầng 4 '; submit();
    expect(navigate).toHaveBeenCalledWith(['/tasks'], { queryParams: { search: 'switch tầng 4', view: 'all' } });
    expect(input.value).toBe('');
  });
});