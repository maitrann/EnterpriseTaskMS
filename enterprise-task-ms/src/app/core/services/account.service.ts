import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL, AUTH_REFRESH_TOKEN_KEY } from '../constants/app.constants';

export interface UserProfileInput { fullName: string; employeeCode: string | null; jobTitle: string | null; departmentId: number | null; }
export interface NewUserInput extends UserProfileInput { email: string; roleId: number; password: string; }

export const PASSWORD_MIN = 8;
export const PASSWORD_MAX = 72;

const REFUSALS: Record<string, string> = {
  Unavailable: 'Chưa kết nối được với dịch vụ tài khoản. Vui lòng thử lại sau.',
  WrongPassword: 'Mật khẩu hiện tại chưa đúng.',
  SamePassword: 'Mật khẩu mới phải khác mật khẩu hiện tại.',
  PasswordRefused: 'Mật khẩu này quá yếu nên không được chấp nhận. Hãy chọn mật khẩu khác.',
  OwnAccount: 'Hãy dùng mục Đổi mật khẩu trong menu tài khoản để đổi mật khẩu của chính bạn.',
  EmailTaken: 'Email này đã có tài khoản.',
  EmployeeCodeTaken: 'Mã nhân viên này đã được dùng.',
  UnknownDepartment: 'Phòng ban này đã ngừng hoạt động. Hãy chọn phòng ban khác.',
  UnknownRole: 'Vai trò này không còn dùng được. Hãy chọn lại.',
  HeadsDepartment: 'Người này đang là trưởng phòng. Hãy đổi trưởng phòng trước khi chuyển họ sang phòng khác.'
};

@Injectable({ providedIn: 'root' })
export class AccountService {
  private readonly http = inject(HttpClient);
  /** Opened from the user menu, shown by the main layout. */
  readonly changingPassword = signal(false);

  changePassword(currentPassword: string, newPassword: string) {
    // Naming this session keeps it signed in while the others end.
    return this.send('post', '/auth/password', { currentPassword, newPassword, refreshToken: localStorage.getItem(AUTH_REFRESH_TOKEN_KEY) });
  }
  createUser(user: NewUserInput) { return this.send('post', '/users', user); }
  updateUser(id: string, user: UserProfileInput) { return this.send('put', `/users/${id}`, user); }
  resetPassword(id: string, newPassword: string) { return this.send('post', `/users/${id}/password`, { newPassword }); }

  private async send(method: 'post' | 'put', path: string, body: object) { await firstValueFrom(this.http[method](`${API_BASE_URL}${path}`, body)); }

  describe(error: unknown) {
    const response = error instanceof HttpErrorResponse ? error : null, reason = String(response?.error?.type ?? '').replace('account:', '');
    if (REFUSALS[reason]) return REFUSALS[reason];
    switch (response?.status) {
      case 400: return 'Thông tin chưa hợp lệ. Hãy kiểm tra lại các ô đã nhập.';
      case 403: return 'Bạn không có quyền thực hiện thao tác này.';
      case 429: return 'Bạn thử quá nhiều lần. Vui lòng chờ một phút.';
      default: return 'Chưa lưu được. Vui lòng kiểm tra kết nối và thử lại.';
    }
  }
}

/** Easy to read aloud: no letters or digits that look alike. */
export function randomPassword(length = 14) {
  const letters = 'abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ23456789';
  let result = '';
  while (result.length < length) for (const byte of crypto.getRandomValues(new Uint8Array(length)))
    // Bytes past the last full round would favour the first letters.
    if (byte < 256 - (256 % letters.length) && result.length < length) result += letters[byte % letters.length];
  return result;
}
