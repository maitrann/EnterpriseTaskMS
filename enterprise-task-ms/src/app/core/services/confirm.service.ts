import { Injectable, signal } from '@angular/core';

export interface ConfirmQuestion { title: string; message: string; confirm: string; cancel?: string; }

/** One question at a time, shown by app-confirm-dialog in the main layout. */
@Injectable({ providedIn: 'root' })
export class ConfirmService {
  readonly question = signal<ConfirmQuestion | null>(null);
  private resolve?: (answer: boolean) => void;

  ask(question: ConfirmQuestion): Promise<boolean> {
    this.answer(false);
    this.question.set(question);
    return new Promise((resolve) => (this.resolve = resolve));
  }

  answer(value: boolean) {
    this.question.set(null);
    this.resolve?.(value);
    this.resolve = undefined;
  }
}
