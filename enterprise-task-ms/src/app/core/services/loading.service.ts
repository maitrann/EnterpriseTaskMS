import { Injectable, signal, untracked } from '@angular/core';

/** Shows the bar only for waits people notice, and joins calls that follow each other closely. */
export const LOADING_SHOW_AFTER_MS = 300;
export const LOADING_HIDE_AFTER_MS = 150;

@Injectable({ providedIn: 'root' })
export class LoadingService {
  readonly visible = signal(false);
  private pending = 0;
  private timer?: ReturnType<typeof setTimeout>;

  /** Returns the function that ends this wait; calling it twice counts once. */
  begin(): () => void {
    this.pending++;
    this.schedule();
    let ended = false;
    return () => {
      if (ended) return;
      ended = true;
      this.pending--;
      this.schedule();
    };
  }

  private schedule() {
    const show = this.pending > 0;
    if (this.timer !== undefined && this.timerShows === show) return;
    clearTimeout(this.timer);
    this.timer = undefined;
    // Calls often start inside an effect. Tracking the bar there would refetch each time it appears or hides.
    if (untracked(this.visible) === show) return;
    this.timerShows = show;
    this.timer = setTimeout(() => {
      this.timer = undefined;
      this.visible.set(show);
    }, show ? LOADING_SHOW_AFTER_MS : LOADING_HIDE_AFTER_MS);
  }
  private timerShows = false;
}