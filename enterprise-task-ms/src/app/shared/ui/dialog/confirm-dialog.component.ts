import { Component, OnDestroy, inject } from '@angular/core';

import { ConfirmService } from '../../../core/services/confirm.service';
import { DialogDirective } from './dialog.directive';

@Component({
  selector: 'app-confirm-dialog',
  imports: [DialogDirective],
  template: `
    @if (service.question(); as question) {
      <div class="modal-backdrop" appDialog (dismiss)="service.answer(false)">
        <section class="confirm surface-card" data-testid="confirm-dialog">
          <h3>{{ question.title }}</h3>
          <p>{{ question.message }}</p>
          <div class="actions">
            <button class="ui-button-ghost" type="button" data-autofocus (click)="service.answer(false)">{{ question.cancel ?? 'Giữ lại' }}</button>
            <button class="ui-button-primary danger" type="button" (click)="service.answer(true)">{{ question.confirm }}</button>
          </div>
        </section>
      </div>
    }
  `,
  styles: `
    .modal-backdrop { position: fixed; inset: 0; z-index: 900; display: flex; align-items: center; justify-content: center; padding: 20px; background: rgba(15, 23, 42, 0.55); }
    .confirm { width: min(440px, 100%); padding: 24px; border-radius: 18px; box-shadow: 0 28px 60px rgba(15, 23, 42, 0.3); }
    h3 { margin: 0; color: var(--etms-text-primary); font-size: 1.15rem; }
    p { margin: 10px 0 0; color: var(--etms-text-muted); font-size: 0.92rem; line-height: 1.6; overflow-wrap: anywhere; }
    .actions { display: flex; flex-wrap: wrap; justify-content: flex-end; gap: 10px; margin-top: 22px; }
    .danger { border-color: #b42318; background: #b42318; color: #fff; }
  `
})
export class ConfirmDialogComponent implements OnDestroy {
  readonly service = inject(ConfirmService);
  ngOnDestroy() { this.service.answer(false); }
}
