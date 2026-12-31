import { TestBed } from '@angular/core/testing';
import { expect, it } from 'vitest';

import { FilePickerComponent } from './file-picker.component';

it('keeps usable files once each, names the refused ones and lets go of one again', () => {
  const fixture = TestBed.createComponent(FilePickerComponent), picker = fixture.componentInstance, root = fixture.nativeElement as HTMLElement;
  const file = (name: string, size = 3) => new File(['x'.repeat(size)], name);
  const large = file('lon.pdf'); Object.defineProperty(large, 'size', { value: 10 * 1024 * 1024 + 1 });
  picker.add([file('a.pdf'), file('b.exe'), file('rong.txt', 0), large]); picker.add([file('a.pdf')]); fixture.detectChanges();
  expect(picker.files().map((item) => item.name)).toEqual(['a.pdf']); expect(picker.problem()).toBe('');
  picker.add([file('b.exe'), large]); expect(picker.problem()).toContain('b.exe, lon.pdf');
  picker.add(['1.txt', '2.txt', '3.txt', '4.txt', '5.txt'].map((name) => file(name))); fixture.detectChanges();
  expect(picker.files()).toHaveLength(5); expect(picker.problem()).toContain('5 tệp đầu tiên');
  (root.querySelector('[aria-label="Bỏ tệp a.pdf"]') as HTMLButtonElement).click();
  expect(picker.files().map((item) => item.name)).not.toContain('a.pdf');
});
