// These mirror the records in src/ErpMcp.Server/Admin/AdminContracts.cs. The server serialises
// with camelCase, so the names match field for field.

export type AuditStatus = "Success" | "Denied" | "Error" | "RateLimited" | "PreviewOnly";

export interface PagedResult<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface AuditEntry {
  id: number;
  occurredAt: string;
  username: string;
  toolName: string;
  status: AuditStatus;
  durationMs: number;
  argumentsRedacted: string;
  detail: string | null;
}

export interface AuditFilterOptions {
  usernames: string[];
  toolNames: string[];
  statuses: AuditStatus[];
}

export interface AuditQuery {
  username?: string;
  toolName?: string;
  status?: string;
  from?: string;
  to?: string;
  page?: number;
  pageSize?: number;
}

export type Access = "allowed" | "masked" | "denied";

export interface PermissionCell {
  role: string;
  tool: string;
  access: Access;
  maskedFields: string[];
  rowScope: string | null;
}

export interface PermissionTool {
  name: string;
  title: string | null;
  description: string | null;
  requiredPermission: string | null;
  isWrite: boolean;
  maskableFields: string[];
  rowScopes: string[];
}

export interface PermissionRole {
  role: string;
  permissions: string[];
  rowScope: string | null;
}

export interface PermissionMatrix {
  roles: PermissionRole[];
  tools: PermissionTool[];
  cells: PermissionCell[];
}

export interface User {
  id: number;
  username: string;
  displayName: string;
  roles: string[];
  warehouses: string[];
  isActive: boolean;
  createdAt: string;
  apiKeyPrefix: string;
}

export interface RotatedKey {
  userId: number;
  username: string;
  apiKey: string;
}

export interface DailyCalls {
  date: string;
  total: number;
  denied: number;
}

export interface Overview {
  days: number;
  totalCalls: number;
  deniedCalls: number;
  previewCalls: number;
  errorCalls: number;
  callsPerDay: DailyCalls[];
  deniedPerRole: { role: string; denied: number }[];
  busiestTools: { toolName: string; calls: number }[];
}
