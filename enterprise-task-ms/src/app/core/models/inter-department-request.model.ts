import { BigIntId, EntityId, Uuid } from './common-id.model';

export type RequestType =
  | 'procurement'
  | 'asset'
  | 'it-support'
  | 'payment'
  | 'recruitment'
  | 'communication-design'
  | 'legal';

export type RequestStatus =
  | 'new'
  | 'received'
  | 'processing'
  | 'waiting-requester'
  | 'waiting-target'
  | 'done'
  | 'closed'
  | 'rejected'
  | 'cancelled';

export type RequestPriority = 'low' | 'medium' | 'high' | 'critical';

export interface RequestDepartmentRef { id: BigIntId | string; name: string; }
export interface RequestOwnerRef { id: Uuid | string; name: string; departmentId: BigIntId | string; departmentName: string; }
export interface RequestSlaPolicy { key: RequestType; label: string; targetHours: number; warnHours: number; }
export interface RequestSlaSnapshot { policyKey: RequestType; policyLabel: string; targetHours: number; warnHours: number; startedAt: string; dueAt: string; remainingHours: number; breached: boolean; }
export interface RequestMessage { id: Uuid | string; authorName: string; authorRole: 'requester' | 'processor' | 'coordinator'; authorDepartment: string; createdAt: string; body: string; }

export interface InterDepartmentRequest {
  id: Uuid | string;
  code: string;
  type: RequestType;
  title: string;
  description: string;
  requesterDepartment: string;
  requesterDepartmentId: string;
  requesterName: string;
  requesterUserId: EntityId;
  targetDepartment: string;
  targetDepartmentId: string;
  owner: string | null;
  ownerId: Uuid | string | null;
  priority: RequestPriority;
  status: RequestStatus;
  createdAt: string;
  updatedAt: string | null;
  receivedAt: string | null;
  closedAt: string | null;
  dueDate: string;
  sla: RequestSlaSnapshot;
  formValues: Record<string, string>;
  latestMessage: string | null;
  note: string | null;
  messages: RequestMessage[];
  /** Decided by the server: may acknowledge, assign, change status and close. */
  canCoordinate: boolean;
}

export interface CreateInterDepartmentRequest {
  type: RequestType;
  title: string;
  description: string;
  targetDepartmentId: string;
  priority: RequestPriority;
  dueDate: string;
  formValues: Record<string, string>;
  note: string;
}

export const REQUEST_STATUS_LABELS: Record<RequestStatus, string> = {
  new: 'Mới gửi',
  received: 'Đã tiếp nhận',
  processing: 'Đang xử lý',
  'waiting-requester': 'Chờ bên gửi phản hồi',
  'waiting-target': 'Chờ bộ phận xử lý cập nhật',
  done: 'Đã hoàn thành',
  closed: 'Đã đóng',
  rejected: 'Từ chối',
  cancelled: 'Đã rút'
};

export const REQUEST_PRIORITY_LABELS: Record<RequestPriority, string> = {
  low: 'Thấp',
  medium: 'Trung bình',
  high: 'Cao',
  critical: 'Khẩn cấp'
};

/** Nothing more happens to these, apart from closing a finished one. */
export const REQUEST_ENDED: RequestStatus[] = ['done', 'closed', 'rejected', 'cancelled'];

/** Steps the server accepts from each status; closing has its own confirmation by the requester. */
export const REQUEST_NEXT_STATUSES: Record<RequestStatus, RequestStatus[]> = {
  new: ['rejected'],
  received: ['rejected'],
  processing: ['waiting-requester', 'waiting-target', 'done', 'rejected'],
  'waiting-requester': ['processing', 'rejected'],
  'waiting-target': ['processing', 'done', 'rejected'],
  done: [],
  closed: [],
  rejected: [],
  cancelled: []
};
