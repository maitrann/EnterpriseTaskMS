import { FocusTrap, FocusTrapFactory } from '@angular/cdk/a11y';
import { AfterViewInit, Directive, ElementRef, EventEmitter, Input, OnDestroy, OnInit, Output, inject } from '@angular/core';

import { ConfirmService } from '../../../core/services/confirm.service';

let nextId = 0;

/**
 * Behaviour shared by every window: Escape and a click beside it close it, focus stays inside and returns afterwards,
 * screen readers hear its title, and nothing typed is dropped without asking.
 *
 * Goes on the backdrop, or on the panel itself when it has no backdrop around it. The value is what the person can
 * change: closing asks first when it differs from the value the window opened with.
 */
@Directive({
  selector: '[appDialog]',
  exportAs: 'appDialog',
  host: {
    '(document:keydown.escape)': 'onEscape($any($event))',
    '(window:beforeunload)': 'onUnload($event)',
    '(mousedown)': 'pressed = $event.target === host',
    '(click)': 'onClick($event)'
  }
})
export class DialogDirective implements OnInit, AfterViewInit, OnDestroy {
  /** Open windows, the topmost last. Only that one reacts to Escape. */
  private static readonly open: DialogDirective[] = [];

  @Input('appDialog') value: unknown;
  @Input() dialogBusy = false;
  @Output() dismiss = new EventEmitter<void>();

  readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly confirm = inject(ConfirmService);
  private readonly traps = inject(FocusTrapFactory);
  private readonly before = document.activeElement as HTMLElement | null;
  private trap?: FocusTrap;
  private initial = '';
  pressed = false;

  get changed() { return JSON.stringify(this.value) !== this.initial; }

  ngOnInit() {
    this.initial = JSON.stringify(this.value);
    DialogDirective.open.push(this);
  }

  ngAfterViewInit() {
    const panel = this.isBackdrop ? (this.host.firstElementChild as HTMLElement) : this.host;
    const heading = panel.querySelector<HTMLElement>('h2, h3');
    if (heading) {
      heading.id ||= `dialog-title-${++nextId}`;
      panel.setAttribute('aria-labelledby', heading.id);
    }
    panel.setAttribute('role', 'dialog');
    panel.setAttribute('aria-modal', 'true');
    panel.tabIndex = -1;
    panel.style.outline = 'none';
    this.trap = this.traps.create(panel);
    (panel.querySelector<HTMLElement>('[data-autofocus]') ?? panel).focus({ preventScroll: true });
  }

  ngOnDestroy() {
    const index = DialogDirective.open.indexOf(this);
    if (index >= 0) DialogDirective.open.splice(index, 1);
    this.trap?.destroy();
    if (this.before?.isConnected) this.before.focus({ preventScroll: true });
  }

  async requestClose() {
    if (this.dialogBusy) return;
    if (this.changed && !(await this.confirm.ask({
      title: 'Bỏ nội dung chưa lưu?', message: 'Những gì bạn vừa nhập trong cửa sổ này sẽ mất.', confirm: 'Bỏ thay đổi', cancel: 'Tiếp tục nhập'
    }))) return;
    if (DialogDirective.open.includes(this)) this.dismiss.emit();
  }

  onEscape(event: KeyboardEvent) {
    // An open dropdown, or a field with its own use of Escape, comes first. A dropdown that was just closed
    // stays on the page while it fades, so its own state counts and not its panel.
    if (event.defaultPrevented || DialogDirective.open.at(-1) !== this || document.querySelector('[role=combobox][aria-expanded=true]')) return;
    event.preventDefault();
    void this.requestClose();
  }

  /** Both press and release must be beside the window: selecting text past its edge does not close it. */
  onClick(event: MouseEvent) {
    if (this.isBackdrop && this.pressed && event.target === this.host) void this.requestClose();
    this.pressed = false;
  }

  onUnload(event: BeforeUnloadEvent) {
    if (this.changed) event.preventDefault();
  }

  private get isBackdrop() { return this.host.classList.contains('modal-backdrop'); }
}
