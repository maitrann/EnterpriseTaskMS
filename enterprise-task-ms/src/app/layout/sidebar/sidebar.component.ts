import { CommonModule } from '@angular/common';
import { Component } from '@angular/core';
import { RouterModule } from '@angular/router';

import { AuthService } from '../../core/services/auth.service';
import { canReadReports } from '../../core/guards/report-reader.guard';
import { canReadAuditLog } from '../../core/guards/audit-reader.guard';

interface MenuGroup {
  title: string;
  adminOnly?: boolean;
  auditOnly?: boolean;
  items: { label: string; icon: string; route: string; reportOnly?: boolean }[];
}

@Component({
  selector: 'app-sidebar',
  standalone: true,
  imports: [
    CommonModule,
    RouterModule
  ],
  templateUrl: './sidebar.component.html',
  styleUrl: './sidebar.component.scss'
})
export class SidebarComponent {
  constructor(public readonly authService: AuthService) {}

  canReport(): boolean { return canReadReports(this.authService); }
  canAudit(): boolean { return canReadAuditLog(this.authService); }

  readonly menuGroups: MenuGroup[] = [
    {
      title: 'Điều hành',
      items: [
        { label: 'Tổng quan', icon: 'pi-chart-bar', route: '/dashboard' },
        { label: 'Dự án', icon: 'pi-folder', route: '/projects' },
        { label: 'Công việc', icon: 'pi-check-square', route: '/tasks' },
        { label: 'Mẫu & việc lặp lại', icon: 'pi-replay', route: '/task-templates', reportOnly: true },
        { label: 'Báo cáo', icon: 'pi-chart-line', route: '/reports', reportOnly: true }
      ]
    },
    {
      title: 'Vận hành nội bộ',
      items: [
        { label: 'Phòng ban', icon: 'pi-building', route: '/departments' },
        { label: 'Yêu cầu liên phòng', icon: 'pi-arrow-right-arrow-left', route: '/inter-department-requests' }
      ]
    },
    {
      title: 'Quản trị',
      adminOnly: true,
      items: [
        { label: 'Người dùng & phân quyền', icon: 'pi-users', route: '/admin/users' },
        { label: 'Quản trị phòng ban', icon: 'pi-sitemap', route: '/admin/departments' },
        { label: 'Công việc đã lưu trữ', icon: 'pi-inbox', route: '/admin/archived-tasks' }
      ]
    },
    {
      title: 'Giám sát',
      auditOnly: true,
      items: [
        { label: 'Nhật ký hệ thống', icon: 'pi-history', route: '/admin/audit' }
      ]
    }
  ];
}
