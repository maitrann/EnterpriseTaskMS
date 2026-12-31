import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { AccountService, PASSWORD_MAX, PASSWORD_MIN } from '../../core/services/account.service';
import { DialogDirective } from '../../shared/ui/dialog/dialog.directive';

@Component({
  selector: 'app-change-password',
  imports: [FormsModule, DialogDirective],
  template: `
    <div class="modal-backdrop" [appDialog]="done() ? '' : draft()" #dialog="appDialog" [dialogBusy]="saving()" (dismiss)="leave()">
      <section class="modal narrow">
        <header class="modal-header">
          <div class="header-copy"><h3>{{ first() ? 'Đặt mật khẩu của riêng bạn' : 'Đổi mật khẩu' }}</h3>
            @if (first()) { <p>Bạn đang dùng mật khẩu tạm do quản trị viên đặt. Hãy đổi trước khi bắt đầu làm việc.</p> }</div>
          @if (!first()) { <button class="close-btn" type="button" (click)="dialog.requestClose()" aria-label="Đóng cửa sổ"><i class="pi pi-times" aria-hidden="true"></i></button> }
        </header>
        @if (done()) {
          <div class="modal-body"><p class="done" role="status">Đã đổi mật khẩu. Các thiết bị khác sẽ phải đăng nhập lại.</p></div>
          <footer class="modal-footer"><div class="footer-actions"><button class="ui-button-primary" type="button" (click)="dialog.requestClose()">Đóng</button></div></footer>
        } @else {
          <form (submit)="$event.preventDefault(); save()">
            <div class="modal-body" [attr.inert]="saving() ? '' : null">
              <div class="field-stack"><label class="field-label" for="password-current">{{ first() ? 'Mật khẩu tạm' : 'Mật khẩu hiện tại' }}</label>
                <input id="password-current" name="current" class="text-field" type="password" autocomplete="current-password" data-autofocus [ngModel]="draft().current" (ngModelChange)="set('current', $event)" /></div>
              <div class="field-stack"><label class="field-label" for="password-next">Mật khẩu mới</label>
                <input id="password-next" name="next" class="text-field" type="password" autocomplete="new-password" [maxlength]="max" aria-describedby="password-rule" [ngModel]="draft().next" (ngModelChange)="set('next', $event)" />
                <small id="password-rule" class="field-helper">Ít nhất {{ min }} ký tự.</small></div>
              <div class="field-stack"><label class="field-label" for="password-again">Nhập lại mật khẩu mới</label>
                <input id="password-again" name="again" class="text-field" type="password" autocomplete="new-password" [maxlength]="max" [ngModel]="draft().again" (ngModelChange)="set('again', $event)" /></div>
            </div>
            <footer class="modal-footer">
              <p class="validation-message" role="alert">{{ error() || hint() }}</p>
              <div class="footer-actions">
                <button class="ui-button-ghost" type="button" (click)="dialog.requestClose()">{{ first() ? 'Đăng xuất' : 'Đóng' }}</button>
                <button class="ui-button-primary" type="submit" [disabled]="saving() || !ready()" [attr.aria-busy]="saving() || null">{{ saving() ? 'Đang lưu...' : 'Đổi mật khẩu' }}</button>
              </div>
            </footer>
          </form>
        }
      </section>
    </div>`,
  styleUrls: ['../../features/task/components/task-create-modal/task-create-modal.component.scss'],
  styles: `.narrow { width: min(480px, 100%); } .done { margin: 0; color: var(--etms-tone-green-fg); font-weight: 600; line-height: 1.6; }`
})
export class ChangePasswordComponent {
  readonly accounts = inject(AccountService);
  /** A temporary password has to be replaced; the only other way out is signing out. */
  readonly first = input(false);
  readonly changed = output<void>();
  readonly left = output<void>();
  readonly min = PASSWORD_MIN;
  readonly max = PASSWORD_MAX;
  readonly draft = signal({ current: '', next: '', again: '' });
  readonly saving = signal(false);
  readonly done = signal(false);
  readonly error = signal('');

  readonly ready = computed(() => { const { current, next, again } = this.draft(); return !!current && next.length >= PASSWORD_MIN && next === again; });
  /** Only about what has been typed so far. */
  readonly hint = computed(() => {
    const { next, again } = this.draft();
    if (next && next.length < PASSWORD_MIN) return `Mật khẩu mới cần ít nhất ${PASSWORD_MIN} ký tự.`;
    return again && !next.startsWith(again) ? 'Hai lần nhập mật khẩu mới chưa giống nhau.' : '';
  });

  set(field: 'current' | 'next' | 'again', value: string) { this.error.set(''); this.draft.update((draft) => ({ ...draft, [field]: value })); }

  leave() {
    this.accounts.changingPassword.set(false);
    this.left.emit();
  }

  async save() {
    if (this.saving() || !this.ready()) return;
    this.saving.set(true); this.error.set('');
    try {
      await this.accounts.changePassword(this.draft().current, this.draft().next);
      this.draft.set({ current: '', next: '', again: '' });
      if (this.first()) this.changed.emit();
      else this.done.set(true);
    } catch (error) { this.error.set(this.accounts.describe(error)); }
    finally { this.saving.set(false); }
  }
}
