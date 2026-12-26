import { User } from '../models/user.model';

export type MockAuthUser = User & {
  password: string;
  departmentCode?: string;
  departmentName?: string;
  requestAccessRole?: 'requester' | 'receiver' | 'coordinator';
  canCreateRequest?: boolean;
};

export const MOCK_ADMIN_USER: MockAuthUser = {
  id: 1,
  username: 'admin',
  email: 'admin@etms.local',
  fullName: 'Trương Trân',
  role: 'System Admin',
  departmentId: 1,
  departmentCode: 'executive',
  departmentName: 'Ban điều hành',
  requestAccessRole: 'coordinator',
  canCreateRequest: true,
  isActive: true,
  createdAt: new Date('2026-04-01T08:00:00'),
  password: 'Admin@123'
};
