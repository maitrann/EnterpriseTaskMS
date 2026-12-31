import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';

import { ConfirmDialogComponent } from './confirm-dialog.component';
import { DialogDirective } from './dialog.directive';

@Component({
  imports: [DialogDirective, ConfirmDialogComponent],
  template: `
    <button id="opener" (click)="open.set(true)">Mở</button>
    @if (open()) {
      <div class="modal-backdrop" [appDialog]="text()" [dialogBusy]="busy()" (dismiss)="open.set(false)">
        <section class="panel"><h3>Sửa tên</h3><input [value]="text()" (input)="text.set($any($event.target).value)" /></section>
      </div>
    }
    <app-confirm-dialog />`
})
class HostComponent { open = signal(false); text = signal('cũ'); busy = signal(false); }

describe('Dialog', () => {
  beforeEach(() => document.body.replaceChildren());

  async function setup() {
    const fixture = TestBed.createComponent(HostComponent);
    document.body.append(fixture.nativeElement);
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    const settle = async () => { fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges(); };
    const escape = async () => { document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', cancelable: true, bubbles: true })); await settle(); };
    const press = async (target: Element, release = target) => {
      target.dispatchEvent(new MouseEvent('mousedown', { bubbles: true })); release.dispatchEvent(new MouseEvent('click', { bubbles: true })); await settle();
    };
    const opener = root.querySelector<HTMLButtonElement>('#opener')!;
    opener.focus(); opener.click(); await settle();
    return { host: fixture.componentInstance, root, settle, escape, press, opener };
  }

  it('has a title and focus, and gives focus back after Escape', async () => {
    const { host, root, escape, opener } = await setup();
    const panel = root.querySelector('.panel')!;
    expect(panel.getAttribute('role')).toBe('dialog');
    expect(document.getElementById(panel.getAttribute('aria-labelledby')!)!.textContent).toBe('Sửa tên');
    expect(document.activeElement).toBe(panel);
    await escape();
    expect(host.open()).toBe(false);
    expect(document.activeElement).toBe(opener);
  });

  it('leaves Escape to an open dropdown, but not to one that is only fading out', async () => {
    const { host, escape } = await setup();
    const list = document.body.appendChild(document.createElement('div'));
    list.innerHTML = '<span role="combobox" aria-expanded="true"></span><div class="p-select-overlay"></div>';
    try {
      await escape(); expect(host.open()).toBe(true);
      list.firstElementChild!.setAttribute('aria-expanded', 'false');
      await escape(); expect(host.open()).toBe(false);
    } finally { list.remove(); }
  });

  it('asks before dropping what was typed, and Escape on the question keeps it', async () => {
    const { host, root, settle, escape, press } = await setup();
    host.text.set('mới'); await settle();
    const question = () => root.querySelector('[data-testid=confirm-dialog]');
    await press(root.querySelector('.modal-backdrop')!);
    expect(question()!.textContent).toContain('Bỏ nội dung chưa lưu?');
    await escape();
    expect(question()).toBeNull();
    expect(host.open()).toBe(true);
    await escape();
    (question()!.querySelector('.danger') as HTMLButtonElement).click(); await settle();
    expect(host.open()).toBe(false);
  });

  it('stays open while saving, and when text is selected past its edge', async () => {
    const { host, root, settle, escape, press } = await setup();
    await press(root.querySelector('input')!, root.querySelector('.modal-backdrop')!);
    expect(host.open()).toBe(true);
    host.busy.set(true); await settle(); await escape();
    expect(host.open()).toBe(true);
    host.busy.set(false); await settle(); await press(root.querySelector('.modal-backdrop')!);
    expect(host.open()).toBe(false);
  });
});
