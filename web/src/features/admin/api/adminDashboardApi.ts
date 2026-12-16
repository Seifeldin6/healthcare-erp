import { apiFetch } from '@/shared/api/client';

/**
 * Admin dashboard — GET /api/admin/dashboard (repo backend 679a664,
 * `AdminEndpoints.cs`, SuperAdmin policy only).
 *
 * One response, no pagination, no filters. The three groups are the
 * platform overview the SuperAdmin sees on `/app/admin/dashboard`:
 * - `tenants` / `consultants`: subscription counts (same six fields —
 *   `TenantDashboardMetrics` / `ConsultantSubscriptionMetrics`);
 *   `expiringWithin30Days` counts only ACTIVE subscriptions whose
 *   expiry falls within the next 30 days.
 * - `activeUsers`: ACTIVE, non-deleted users grouped by role
 *   (`UserRoleMetrics`); `totalActive` is the sum across roles.
 * - `generatedAtUtc`: when the backend computed the snapshot.
 *
 * JSON is camelCase, like every other response in this console.
 */
export interface SubscriptionMetrics {
  total: number;
  active: number;
  pending: number;
  suspended: number;
  expired: number;
  expiringWithin30Days: number;
}

export interface ActiveUserMetrics {
  totalActive: number;
  superAdmins: number;
  tenantAdmins: number;
  doctors: number;
  receptionists: number;
  nurses: number;
  consultants: number;
  patients: number;
}

export interface AdminDashboardResponse {
  tenants: SubscriptionMetrics;
  consultants: SubscriptionMetrics;
  activeUsers: ActiveUserMetrics;
  generatedAtUtc: string;
}

/** Query keys for the admin dashboard (same shape as consultationKeys). */
export const adminDashboardKeys = {
  dashboard: ['admin', 'dashboard'] as const,
} as const;

export const adminDashboardApi = {
  /**
   * GET /api/admin/dashboard — SuperAdmin only (the backend enforces
   * the "SuperAdmin" policy). Errors use the standard envelope; a 403
   * here means the caller is not a SuperAdmin.
   */
  getDashboard(): Promise<AdminDashboardResponse> {
    return apiFetch<AdminDashboardResponse>('/admin/dashboard');
  },
};
