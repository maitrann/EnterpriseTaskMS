import { CommonModule, DatePipe } from '@angular/common';
import { Component, EventEmitter, Input, Output } from '@angular/core';

import { Task } from '../../../../core/models/task.model';
import { labelClass } from '../../../../core/utils/task-label';
import { getTaskDueLabel, getTaskDueState } from '../../../../core/utils/task-due';

@Component({
  selector: 'app-task-card',
  standalone: true,
  imports: [CommonModule, DatePipe],
  templateUrl: './task-card.component.html',
  styleUrl: './task-card.component.scss'
})
export class TaskCardComponent {
  @Input() task!: Task;
  @Input() canEdit = true;
  @Input() opening = false;
  @Input() assigneeLabel = 'Chưa phân công';

  @Output() open = new EventEmitter<Task>();
  @Output() edit = new EventEmitter<void>();
  @Output() label = new EventEmitter<string>();

  readonly labelClass = labelClass;

  openDetail() {
    this.open.emit(this.task);
  }

  get priorityLabel() {
    switch (this.task.priorityId) {
      case 1:
        return 'Thấp';
      case 2:
        return 'Trung bình';
      case 3:
        return 'Cao';
      case 4:
        return 'Khẩn cấp';
      default:
        return 'Chưa chọn';
    }
  }

  get dueStatus() {
    return getTaskDueState(this.task);
  }

  get dueLabel() {
    return getTaskDueLabel(this.task);
  }

  get isOverdueHighlight() {
    return this.dueStatus === 'overdue';
  }

  get estimatedLabel() {
    return `${this.task.estimatedHours ?? 0}h`;
  }

  get actualLabel() {
    return `${this.task.actualHours ?? 0}h`;
  }
}
