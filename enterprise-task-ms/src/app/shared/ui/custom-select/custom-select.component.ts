import { CommonModule } from '@angular/common';
import { Component, EventEmitter, Input, OnDestroy, Output, ViewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MultiSelectModule } from 'primeng/multiselect';
import { SelectModule } from 'primeng/select';
import { Subject, takeUntil } from 'rxjs';

export interface CustomSelectOption<T = string | number | null> {
  value: T;
  label: string;
  description?: string;
  groupLabel?: string;
}

@Component({
  selector: 'app-custom-select',
  standalone: true,
  imports: [CommonModule, FormsModule, SelectModule, MultiSelectModule],
  templateUrl: './custom-select.component.html',
  styleUrl: './custom-select.component.scss'
})
export class CustomSelectComponent implements OnDestroy {
  private static nextInstanceId = 0;
  private static readonly overlayOpened = new Subject<number>();

  private readonly instanceId = CustomSelectComponent.nextInstanceId++;
  private readonly destroy$ = new Subject<void>();

  @ViewChild('singleSelect') private singleSelect?: { hide?: () => void };
  @ViewChild('multiSelect') private multiSelect?: { hide?: () => void };

  @Input() options: Array<CustomSelectOption> = [];
  @Input() value: string | number | null | Array<string | number> = null;
  @Input() multiple = false;
  @Input() placeholder = 'Chưa chọn';
  @Input() searchPlaceholder = 'Tìm kiếm...';
  @Input() emptyLabel = 'Không có lựa chọn';
  @Input() helperLabel = '';
  @Input() disabled = false;
  @Input() searchable = true;
  @Input() size: 'default' | 'compact' = 'default';

  @Output() valueChange = new EventEmitter<string | number | null | Array<string | number>>();

  constructor() {
    CustomSelectComponent.overlayOpened
      .pipe(takeUntil(this.destroy$))
      .subscribe((openedInstanceId) => {
        if (openedInstanceId !== this.instanceId) {
          this.hideOverlay();
        }
      });
  }

  get normalizedValue() {
    return this.multiple ? (Array.isArray(this.value) ? this.value : []) : this.value;
  }

  emitValue(value: string | number | null | Array<string | number>) {
    this.valueChange.emit(value);
  }

  handleOverlayShow() {
    CustomSelectComponent.overlayOpened.next(this.instanceId);
  }

  ngOnDestroy() {
    this.destroy$.next();
    this.destroy$.complete();
  }

  private hideOverlay() {
    this.singleSelect?.hide?.();
    this.multiSelect?.hide?.();
  }
}
