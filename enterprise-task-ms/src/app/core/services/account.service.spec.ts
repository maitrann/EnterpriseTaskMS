import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ChangePasswordComponent } from '../../layout/change-password/change-password.component';
import { UserFormComponent } from '../../features/admin/users/user-form.component';
import { AccountService, randomPassword } from './account.service';

const refused = (type: string) => new HttpErrorResponse({ status: 409, error: { type: `account:${type}` } });

describe('Accounts', () => {
  let service: AccountService;
  beforeEach(() => {
    service = Object.assign(Object.create(AccountService.prototype), { changingPassword: { set: vi.fn() }, changePassword: vi.fn(), createUser: vi.fn(), updateUser: vi.fn(), resetPassword: vi.fn() });
    TestBed.configureTestingModule({ providers: [{ provide: AccountService, useValue: service }] });
  });

  it('makes passwords that are long enough, different and free of look-alikes', () => {
    const made = Array.from({ length: 50 }, () => randomPassword());
    expect(new Set(made).size).toBe(50);
    expect(made.every((password) => /^[a-zA-Z2-9]{14}$/.test(password) && !/[iloIO]/.test(password))).toBe(true);
  });

  it('changes a password only when both entries agree, and says why it was refused', async () => {
    const form = TestBed.createComponent(ChangePasswordComponent).componentInstance;
    form.set('current', 'cu-cu-cu'); form.set('next', 'ngan'); expect(form.hint()).toContain('ít nhất 8');
    form.set('next', 'mat-khau-moi'); form.set('again', 'mat-khau'); expect([form.hint(), form.ready()]).toEqual(['', false]);
    form.set('again', 'khac'); expect(form.hint()).toContain('chưa giống nhau');
    await form.save(); expect(service.changePassword).not.toHaveBeenCalled();
    form.set('again', 'mat-khau-moi');
    vi.mocked(service.changePassword).mockRejectedValueOnce(refused('WrongPassword')); await form.save();
    expect(form.error()).toBe('Mật khẩu hiện tại chưa đúng.'); expect(form.draft().next).toBe('mat-khau-moi');
    await form.save(); expect(form.done()).toBe(true); expect(form.draft().next).toBe('');
  });

  it('asks for a new password in place of a temporary one, and offers only to sign out instead', async () => {
    const fixture = TestBed.createComponent(ChangePasswordComponent), form = fixture.componentInstance, changed = vi.fn();
    fixture.componentRef.setInput('first', true); form.changed.subscribe(changed); fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.textContent).toContain('mật khẩu tạm do quản trị viên đặt');
    expect(root.querySelector('.close-btn')).toBeNull(); expect(root.querySelector('.footer-actions')!.textContent).toContain('Đăng xuất');
    form.set('current', 'tam-thoi-1'); form.set('next', 'cua-rieng-toi'); form.set('again', 'cua-rieng-toi');
    vi.mocked(service.changePassword).mockRejectedValueOnce(refused('SamePassword')); await form.save(); expect(changed).not.toHaveBeenCalled();
    await form.save(); expect(changed).toHaveBeenCalledOnce(); expect(form.done()).toBe(false);
  });

  it('creates an account with the least rights chosen, and keeps the form after a refusal', async () => {
    const fixture = TestBed.createComponent(UserFormComponent);
    fixture.componentRef.setInput('mode', 'create');
    fixture.componentRef.setInput('roles', [{ id: 1, code: 'admin', name: 'Quản trị viên' }, { id: 4, code: 'employee', name: 'Nhân viên' }]);
    fixture.detectChanges();
    const form = fixture.componentInstance, saved = vi.fn(); form.saved.subscribe(saved);
    expect(form.invalid()).toContain('email');
    form.set('email', ' an@cty.vn '); form.set('fullName', 'An'); expect(form.invalid()).toBe('');
    vi.mocked(service.createUser).mockRejectedValueOnce(refused('EmailTaken')); await form.save();
    expect(form.error()).toBe('Email này đã có tài khoản.'); expect(saved).not.toHaveBeenCalled();
    await form.save();
    expect(service.createUser).toHaveBeenLastCalledWith({ email: 'an@cty.vn', fullName: 'An', employeeCode: null, jobTitle: null, departmentId: null, roleId: 4, password: form.draft().password });
    expect(saved.mock.calls[0][0]).not.toContain(form.draft().password);
  });
});
