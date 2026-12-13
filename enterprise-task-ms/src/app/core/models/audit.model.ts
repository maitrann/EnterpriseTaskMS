// P2-03 central audit. Mirrors EnterpriseTask.Application.Audit DTOs.

export type AuditValue = Record<string, unknown> | null;

export interface AuditPage<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalItems: number;
  totalPages: number;
}

/** Task timeline entry. The API never sends IP address or user agent here. */
export interface TaskTimelineEntry {
  id: string;
  createdAt: string;
  actorId: string | null;
  actorName: string | null;
  action: string;
  entityName: string;
  entityId: string;
  correlationId: string | null;
  oldValue: AuditValue;
  newValue: AuditValue;
}

/** System audit row (admin / department-scoped manager only). */
export interface AuditLogEntry extends TaskTimelineEntry {
  taskId: string | null;
  departmentId: number | null;
  relatedDepartmentId: number | null;
  ipAddress: string | null;
  userAgent: string | null;
}

export interface AuditLogFilter {
  action?: string;
  entityName?: string;
  entityId?: string;
  actorId?: string;
  from?: string;
  to?: string;
  page: number;
  pageSize: number;
}

/** Consecutive timeline entries from one API request, shown as one item. */
export interface TimelineGroup {
  key: string;
  createdAt: string;
  actorName: string | null;
  entries: TaskTimelineEntry[];
}
