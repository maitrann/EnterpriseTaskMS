import { HttpClient } from '@angular/common/http';
import { Injectable, computed, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { API_BASE_URL } from '../constants/app.constants';
import {
  DepartmentCard,
  DepartmentCreateRequest,
  DepartmentListItem,
  DepartmentManagerAssignmentRequest,
  DepartmentOption,
  DepartmentTreeNode,
  DepartmentUpdateRequest
} from '../models/department-card.model';

@Injectable({ providedIn: 'root' })
export class DepartmentService {
  readonly departmentCards = signal<DepartmentCard[]>([]);
  readonly cardsLoading = signal(false);
  readonly cardsError = signal('');
  readonly departmentOptions = signal<DepartmentOption[]>([]);
  readonly departmentList = signal<DepartmentListItem[]>([]);
  readonly departmentTree = signal<DepartmentTreeNode[]>([]);

  readonly summaryCards = computed(() => {
    const departments = this.departmentCards();
    const totalMembers = departments.reduce((sum, department) => sum + department.members, 0);
    const activeTasks = departments.reduce((sum, department) => sum + department.activeTasks, 0);
    const completedTasks = departments.reduce((sum, department) => sum + department.completedTasks, 0);
    const overdueTasks = departments.reduce((sum, department) => sum + department.overdueTasks, 0);

    return [
      { label: 'Tổng phòng ban', value: departments.length, helper: 'Phòng ban bạn được xem' },
      { label: 'Nhân sự', value: totalMembers, helper: 'Tổng thành viên đang phân bổ' },
      { label: 'Task đang mở', value: activeTasks, helper: 'Chưa hoàn thành, đóng hoặc hủy' },
      { label: 'Trễ hạn', value: overdueTasks, helper: 'Đang mở và đã quá hạn' },
      { label: 'Đã hoàn tất', value: completedTasks, helper: 'Đã hoàn thành hoặc đã đóng' }
    ];
  });

  constructor(
    private readonly http: HttpClient
  ) {
    void this.loadOptions();
  }

  /** Loaded by the screens that show the cards, so the figures are fresh on every visit. */
  async loadCards() {
    this.cardsLoading.set(true);
    this.cardsError.set('');
    try {
      this.departmentCards.set(
        await firstValueFrom(this.http.get<DepartmentCard[]>(`${API_BASE_URL}/departments/cards`))
      );
    } catch {
      this.departmentCards.set([]);
      this.cardsError.set('Không thể tải số liệu phòng ban. Vui lòng thử lại.');
    } finally {
      this.cardsLoading.set(false);
    }
  }

  async loadOptions() {
    try {
      this.departmentOptions.set(
        await firstValueFrom(this.http.get<DepartmentOption[]>(`${API_BASE_URL}/departments/options`))
      );
    } catch {
      this.departmentOptions.set([]);
    }
  }

  async loadAdminList(includeInactive = true) {
    try {
      this.departmentList.set(
        await firstValueFrom(
          this.http.get<DepartmentListItem[]>(`${API_BASE_URL}/departments`, {
            params: { includeInactive }
          })
        )
      );
    } catch {
      this.departmentList.set([]);
    }
  }

  async loadAdminTree(includeInactive = true) {
    try {
      this.departmentTree.set(
        await firstValueFrom(
          this.http.get<DepartmentTreeNode[]>(`${API_BASE_URL}/departments/tree`, {
            params: { includeInactive }
          })
        )
      );
    } catch {
      this.departmentTree.set([]);
    }
  }

  async createDepartment(request: DepartmentCreateRequest) {
    await firstValueFrom(this.http.post(`${API_BASE_URL}/departments`, request));
    await this.reloadAdminContracts();
  }

  async updateDepartment(departmentId: number, request: DepartmentUpdateRequest) {
    await firstValueFrom(this.http.put(`${API_BASE_URL}/departments/${departmentId}`, request));
    await this.reloadAdminContracts();
  }

  async assignDepartmentManager(departmentId: number, request: DepartmentManagerAssignmentRequest) {
    await firstValueFrom(this.http.put(`${API_BASE_URL}/departments/${departmentId}/manager`, request));
    await this.reloadAdminContracts();
  }

  async deactivateDepartment(departmentId: number) {
    await firstValueFrom(this.http.post(`${API_BASE_URL}/departments/${departmentId}/deactivate`, {}));
    await this.reloadAdminContracts();
  }

  private async reloadAdminContracts() {
    await Promise.all([
      this.loadOptions(),
      this.loadAdminList(),
      this.loadAdminTree()
    ]);
  }
}
