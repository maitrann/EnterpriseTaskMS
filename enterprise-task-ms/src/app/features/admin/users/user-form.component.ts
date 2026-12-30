import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { AdminUser } from '../../../core/models/user.model';
import { AccountService, PASSWORD_MAX, PASSWORD_MIN, randomPassword } from '../../../core/services/account.service';
import { CustomSelectComponent, CustomSelectOption } from '../../../shared/ui/custom-select/custom-select.component';
import { DialogDirective } from '../../../shared/ui/dialog/dialog.directive';

export type UserFormMode = 'create' | 'edit' | 'password';

/** Creates an account, changes its details, or gives it a new password. */
@Component({
  selector: 'app-user-form',
  imports: [FormsModule, CustomSelectComponent, DialogDirective],
  templateUrl: './user-form.component.html',
  styleUrls: ['../../task/components/task-create-modal/task-create-modal.component.scss'],
  styles: `.narrow { width: min(720px, 100%); } .password-row { display: flex; gap: 8px; } .password-row input { flex: 1; min-width: 0; font-family: ui-monospace, Consolas, monospace; } .password-row button { flex: 0 0 auto; }`
})
export class UserFormComponent implements OnInit {
  private readonly accounts = inject(AccountService);
  readonly mode = input.required<UserFormMode>();
  readonly user = input<AdminUser | null>(null);
  readonly roles = input<{ id: number; name: string; code: string }[]>([]);
  readonly departments = input<{ id: number; name: string }[]>([]);
  readonly saved = output<string>();
  readonly closed = output<void>();

  readonly max = PASSWORD_MAX;
  readonly draft = signal({ email: '', fullName: '', employeeCode: '', jobTitle: '', departmentId: null as number | null, roleId: null as number | null, password: '' });
  readonly saving = signal(false);
  readonly error = signal('');

  readonly title = computed(() => ({ create: 'Tạo tài khoản', edit: 'Sửa thông tin người dùng', password: 'Đặt lại mật khẩu' })[this.mode()]);
  readonly name = computed(() => this.user()?.fullName || this.user()?.email || '');
  readonly roleOptions = computed<CustomSelectOption[]>(() => this.roles().map((role) => ({ value: role.id, label: role.name })));
  readonly departmentOptions = computed<CustomSelectOption[]>(() => [{ value: null, label: 'Chưa gán phòng ban' }, ...this.departments().map((item) => ({ value: item.id, label: item.name }))]);
  readonly moves = computed(() => this.mode() === 'edit' && this.draft().departmentId !== (this.user()?.departmentId ?? null));
  readonly invalid = computed(() => {
    const draft = this.draft(), mode = this.mode();
    if (mode === 'create' && !/^\S+@\S+\.\S+$/.test(draft.email.trim())) return 'Nhập email dùng để đăng nhập.';
    if (mode !== 'password' && !draft.fullName.trim()) return 'Nhập họ tên.';
    if (mode === 'create' && !draft.roleId) return 'Chọn vai trò.';
    if (mode !== 'edit' && draft.password.length < PASSWORD_MIN) return `Mật khẩu cần ít nhất ${PASSWORD_MIN} ký tự.`;
    return '';
  });

  ngOnInit() {
    const user = this.user();
    this.draft.update((draft) => ({ ...draft, fullName: user?.fullName ?? '', employeeCode: user?.employeeCode ?? '', jobTitle: user?.jobTitle ?? '', departmentId: user?.departmentId ?? null,
      // Least rights first.
      roleId: this.mode() === 'create' ? this.roles().find((role) => role.code === 'employee')?.id ?? null : null, password: this.mode() === 'edit' ? '' : randomPassword() }));
  }

  set<K extends keyof ReturnType<typeof this.draft>>(field: K, value: ReturnType<typeof this.draft>[K]) { this.error.set(''); this.draft.update((draft) => ({ ...draft, [field]: value })); }
  newPassword() { this.set('password', randomPassword()); }

  async save() {
    const draft = this.draft(), mode = this.mode(), id = this.user()?.id;
    if (this.saving() || this.invalid()) return;
    this.saving.set(true); this.error.set('');
    const profile = { fullName: draft.fullName.trim(), employeeCode: draft.employeeCode.trim() || null, jobTitle: draft.jobTitle.trim() || null, departmentId: draft.departmentId };
    try {
      if (mode === 'create') await this.accounts.createUser({ ...profile, email: draft.email.trim(), roleId: draft.roleId!, password: draft.password });
      else if (mode === 'edit') await this.accounts.updateUser(id!, profile);
      else await this.accounts.resetPassword(id!, draft.password);
      this.saved.emit(mode === 'create' ? `Đã tạo tài khoản ${draft.email.trim()}. Hãy gửi mật khẩu cho người dùng qua kênh riêng.`
        : mode === 'edit' ? `Đã lưu thông tin ${profile.fullName}.` : `Đã đặt lại mật khẩu cho ${this.name()}. Mọi phiên đăng nhập của họ đã kết thúc.`);
    } catch (error) { this.error.set(this.accounts.describe(error)); }
    finally { this.saving.set(false); }
  }
}
