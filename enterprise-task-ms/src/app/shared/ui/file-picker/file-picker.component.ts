import { Component, input, model, signal } from '@angular/core';

import { ATTACHMENT_EXTENSIONS, ATTACHMENT_MAX_BYTES } from '../../../core/models/attachment.model';

const MAX_FILES = 5;

/** Files to send along with something that is not saved yet. */
@Component({
  selector: 'app-file-picker',
  template: `
    <label class="drop" [class.over]="over()" (dragover)="$event.preventDefault(); over.set(true)" (dragleave)="over.set(false)" (drop)="drop($event)">
      <i class="pi pi-cloud-upload" aria-hidden="true"></i>
      <span><strong>Chọn tệp</strong> hoặc kéo thả vào đây</span>
      <small>PDF, PNG, JPEG hoặc TXT, tối đa 10 MB mỗi tệp, ${MAX_FILES} tệp. {{ hint() }}</small>
      <input type="file" multiple [accept]="accept" (change)="choose($event)" />
    </label>
    @if (problem()) { <p class="problem" role="alert">{{ problem() }}</p> }
    @if (files().length) {
      <ul>
        @for (file of files(); track file) {
          <li><i class="pi pi-file" aria-hidden="true"></i><span>{{ file.name }}</span>
            <button type="button" [attr.aria-label]="'Bỏ tệp ' + file.name" (click)="remove(file)"><i class="pi pi-times" aria-hidden="true"></i></button></li>
        }
      </ul>
    }`,
  styles: `
    :host { display: grid; gap: 8px; }
    .drop { position: relative; display: flex; flex-direction: column; align-items: center; gap: 3px; padding: 14px; border: 1.5px dashed var(--etms-border-strong); border-radius: 14px; background: var(--etms-surface); color: var(--etms-text-muted); font-size: 0.88rem; text-align: center; cursor: pointer; }
    .drop:hover, .drop.over, .drop:focus-within { border-color: var(--etms-primary); background: var(--etms-tone-blue-bg); }
    .drop .pi, .drop strong { color: var(--etms-primary); }
    .drop .pi { font-size: 1.3rem; }
    small { color: var(--etms-text-secondary); font-size: 0.76rem; }
    input { position: absolute; width: 1px; height: 1px; opacity: 0; }
    ul { display: grid; gap: 6px; margin: 0; padding: 0; list-style: none; }
    li { display: flex; align-items: center; gap: 8px; padding: 4px 4px 4px 12px; border: 1px solid var(--etms-border); border-radius: 10px; background: var(--etms-surface); color: var(--etms-text-primary); font-size: 0.86rem; }
    li span { flex: 1; min-width: 0; overflow-wrap: anywhere; }
    li button { display: grid; place-items: center; width: 32px; height: 32px; border-radius: 8px; background: transparent; color: var(--etms-text-muted); cursor: pointer; }
    li button:hover { background: var(--etms-tone-red-bg); color: var(--etms-tone-red-fg); }
    .problem { margin: 0; padding: 8px 12px; border-radius: 10px; background: var(--etms-tone-red-bg); color: var(--etms-tone-red-fg); font-size: 0.84rem; }
  `
})
export class FilePickerComponent {
  readonly files = model<File[]>([]);
  readonly hint = input('');
  readonly over = signal(false);
  readonly problem = signal('');
  readonly accept = ATTACHMENT_EXTENSIONS.join(',');

  choose(event: Event) {
    const input = event.target as HTMLInputElement;
    this.add([...(input.files ?? [])]);
    input.value = '';
  }
  drop(event: DragEvent) {
    event.preventDefault(); this.over.set(false);
    this.add([...(event.dataTransfer?.files ?? [])]);
  }
  remove(file: File) { this.problem.set(''); this.files.update((files) => files.filter((item) => item !== file)); }

  add(chosen: File[]) {
    const known = (file: File, files: File[]) => files.some((item) => item.name === file.name && item.size === file.size);
    const usable = chosen.filter((file) => file.size > 0 && file.size <= ATTACHMENT_MAX_BYTES && ATTACHMENT_EXTENSIONS.includes('.' + file.name.split('.').pop()?.toLowerCase()));
    const refused = chosen.filter((file) => !usable.includes(file)).map((file) => file.name);
    const next = [...this.files()];
    for (const file of usable) if (!known(file, next)) next.push(file);
    this.problem.set([refused.length && `Không nhận ${refused.join(', ')}: tệp rỗng, quá 10 MB hoặc sai loại.`, next.length > MAX_FILES && `Chỉ giữ ${MAX_FILES} tệp đầu tiên.`].filter(Boolean).join(' '));
    this.files.set(next.slice(0, MAX_FILES));
  }
}
