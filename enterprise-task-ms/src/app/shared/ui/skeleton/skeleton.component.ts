import { Component, computed, input } from '@angular/core';

/** Grey blocks in place of content that is on its way. The parent's grid or gap lays them out. */
@Component({
  selector: 'app-skeleton',
  standalone: true,
  template: `@for (item of items(); track item) { <span class="ds-skeleton" [style.min-height.px]="height()"></span> }`,
  styles: [':host{display:contents}'],
  host: { 'aria-hidden': 'true' }
})
export class SkeletonComponent {
  readonly count = input(3);
  readonly height = input(64);
  readonly items = computed(() => Array.from({ length: this.count() }, (_, index) => index));
}