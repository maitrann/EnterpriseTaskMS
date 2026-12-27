import { Component, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationCancel, NavigationEnd, NavigationError, NavigationStart, Router, RouterOutlet } from '@angular/router';

import { LoadingService } from './core/services/loading.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet],
  templateUrl: './app.html',
  styleUrls: ['./app.scss']
})
export class App {
  private readonly loadingService = inject(LoadingService);
  readonly loading = this.loadingService.visible;

  constructor() {
    // A page's code is fetched on first visit, before the page can show anything itself.
    let end: (() => void) | undefined;
    inject(Router).events.pipe(takeUntilDestroyed()).subscribe((event) => {
      if (event instanceof NavigationStart) { end?.(); end = this.loadingService.begin(); }
      else if (event instanceof NavigationEnd || event instanceof NavigationCancel || event instanceof NavigationError) end?.();
    });
  }
}