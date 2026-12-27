import { LoadingPanelComponent } from '../../shared/ui/loading-panel/loading-panel.component';
import { CommonModule } from '@angular/common';
import { Component, inject } from '@angular/core';
import { RouterModule } from '@angular/router';

import { AuthService } from '../../core/services/auth.service';
import { DepartmentService } from '../../core/services/department.service';

@Component({
  standalone: true,
  selector: 'app-department',
  imports: [CommonModule, RouterModule, LoadingPanelComponent],
  templateUrl: './department.component.html',
  styleUrls: ['./department.component.scss']
})
export class DepartmentComponent {
  private readonly departmentService = inject(DepartmentService);

  readonly isAdmin = inject(AuthService).isAdmin();
  readonly departments = this.departmentService.departmentCards;
  readonly summaryCards = this.departmentService.summaryCards;
  readonly loading = this.departmentService.cardsLoading;
  readonly error = this.departmentService.cardsError;

  constructor() {
    void this.load();
  }

  load() {
    return this.departmentService.loadCards();
  }
}
