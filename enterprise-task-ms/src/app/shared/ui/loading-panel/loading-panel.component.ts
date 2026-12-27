import { Component, input } from '@angular/core';

/** Takes the place of content that is on its way: one large spinner that says what is being fetched. */
@Component({
  selector: 'app-loading-panel',
  standalone: true,
  template: `<span class="spinner" aria-hidden="true"></span><strong>{{ label() }}</strong><small>Vui lòng chờ trong giây lát</small>`,
  styleUrl: './loading-panel.component.scss',
  host: { role: 'status' }
})
export class LoadingPanelComponent {
  readonly label = input('Đang tải dữ liệu...');
}