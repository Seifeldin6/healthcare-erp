import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/**
 * Tenant staff roles (repo backend 679a664, `TenantEndpoints.cs` —
 * `UserRole`). A TenantAdmin can only provision these three here:
 * creating a TenantAdmin (or any privileged role) through this
 * endpoint is 403 FORBIDDEN. The list endpoint likewise returns only
 * these three roles for the caller's tenant.
 */
export type TenantStaffRole = 'Doctor' | 'Reception' | 'Nurse';

export const TENANT_STAFF_ROLES: readonly TenantStaffRole[] = [
  'Doctor',
  'Reception',
  'Nurse',
] as const;

/**
 * TenantStaffResponse (repo backend 679a664, `TenantEndpoints.cs`).
 * `role` is the backend's `UserRole.ToString()` — one of the three
 * roles above on every path that returns it.
 */
export interface TenantStaffResponse {
  id: string;
  tenantId: string | null;
  email: string;
  phoneNumber: string;
  fullName: string;
  role: TenantStaffRole;
  isActive: boolean;
  createdAtUtc: string;
}

/**
 * CreateTenantStaffRequest (repo backend 679a664). `reason` is the
 * optional audit reason (null when the form leaves it blank).
 */
export interface CreateTenantStaffRequest {
  email: string;
  phoneNumber: string;
  password: string;
  fullName: string;
  role: TenantStaffRole;
  reason: string | null;
}

/** UpdateTenantStaffStatusRequest — `reason` is the optional audit reason. */
export interface UpdateTenantStaffStatusRequest {
  isActive: boolean;
  reason: string | null;
}

const base = '/tenant/staff';

/** Query keys for the tenant staff list. */
export const tenantStaffKeys = {
  list: ['tenant', 'staff', 'list'] as const,
} as const;

/**
 * List query for GET /api/tenant/staff. The backend takes
 * `PagedRequest` (pageNumber/pageSize) plus optional `role` and
 * `isActive` filters, newest first. Filters are passed through only
 * when set — the query builder drops `undefined`, and the resolver
 * keeps them out of the resolved object too so the query key stays
 * clean.
 */
export interface TenantStaffListQuery {
  pageNumber?: number;
  pageSize?: number;
  role?: TenantStaffRole;
  isActive?: boolean;
}

export function resolveTenantStaffListQuery(query: TenantStaffListQuery = {}): {
  pageNumber: number;
  pageSize: number;
  role?: TenantStaffRole;
  isActive?: boolean;
} {
  return {
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(50, Math.max(1, Math.floor(query.pageSize ?? 20))),
    ...(query.role ? { role: query.role } : {}),
    ...(query.isActive !== undefined ? { isActive: query.isActive } : {}),
  };
}

export const tenantStaffApi = {
  /**
   * GET /api/tenant/staff — TenantAdmin only (the backend enforces
   * the "TenantAdmin" policy and returns 403 FORBIDDEN when the
   * caller has no tenant context — a SuperAdmin gets 403 here).
   * Returns PagedResult<TenantStaffResponse>, newest first.
   */
  listTenantStaff(query: TenantStaffListQuery = {}): Promise<PagedResult<TenantStaffResponse>> {
    const { pageNumber, pageSize, role, isActive } = resolveTenantStaffListQuery(query);
    return apiFetch<PagedResult<TenantStaffResponse>>(base, {
      query: {
        pageNumber,
        pageSize,
        ...(role ? { role } : {}),
        ...(isActive !== undefined ? { isActive } : {}),
      },
    });
  },

  /**
   * POST /api/tenant/staff — TenantAdmin only. 201 with the created
   * TenantStaffResponse. 400 VALIDATION_ERROR (missing field), 409
   * EMAIL_ALREADY_EXISTS / PHONE_ALREADY_EXISTS, 403 FORBIDDEN
   * (no tenant context, or a role outside Doctor/Reception/Nurse).
   */
  createTenantStaff(request: CreateTenantStaffRequest): Promise<TenantStaffResponse> {
    return apiFetch<TenantStaffResponse>(base, { method: 'POST', body: request });
  },

  /**
   * PATCH /api/tenant/staff/{userId}/status — TenantAdmin only.
   * 200 with the updated TenantStaffResponse. 403 FORBIDDEN
   * (cross-tenant user or privileged role), 404 USER_NOT_FOUND.
   * Deactivating also revokes the user's refresh tokens (backend).
   */
  updateTenantStaffStatus(
    userId: string,
    request: UpdateTenantStaffStatusRequest,
  ): Promise<TenantStaffResponse> {
    return apiFetch<TenantStaffResponse>(`${base}/${userId}/status`, {
      method: 'PATCH',
      body: request,
    });
  },
};
