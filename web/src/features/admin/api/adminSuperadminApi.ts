import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/**
 * SuperAdmin accounts — GET / POST / PATCH under /api/admin/superadmins
 * (repo backend 679a664, `AdminEndpoints.cs`, SuperAdmin policy only).
 *
 * `AdminUserResponse` field names are the backend record's (PascalCase
 * in C#, camelCase over the wire): `id, tenantId, email, phoneNumber,
 * fullName, role, isActive, createdAtUtc`. SuperAdmins are
 * platform-wide, so `tenantId` is always null. `role` is always
 * `"SuperAdmin"` — it is carried for completeness, never gated on
 * here (the page itself is SuperAdmin-only by route).
 */
export interface AdminUserResponse {
  id: string;
  tenantId: string | null;
  email: string;
  phoneNumber: string;
  fullName: string;
  role: string;
  isActive: boolean;
  createdAtUtc: string;
}

/**
 * CreateSuperAdminRequest (repo backend 679a664,
 * `AdminEndpoints.cs`). Only the four fields are required — the
 * backend 400s `VALIDATION_ERROR` when any is blank. `reason` is the
 * optional audit reason (null when empty, same convention as the
 * provision-consultant form).
 */
export interface CreateSuperadminRequest {
  email: string;
  phoneNumber: string;
  password: string;
  fullName: string;
  reason: string | null;
}

/**
 * UpdateAccountStatusRequest (repo backend 679a664,
 * `AdminEndpoints.cs`). `reason` is the optional audit reason. The
 * backend guards deactivation: 409 `CANNOT_DEACTIVATE_SELF` (own
 * account) and 409 `LAST_SUPERADMIN_PROTECTED` (the last active one);
 * 404 `USER_NOT_FOUND` when the account is gone.
 */
export interface UpdateSuperadminStatusRequest {
  isActive: boolean;
  reason: string | null;
}

export interface SuperadminListQuery {
  pageNumber?: number;
  pageSize?: number;
}

export interface ResolvedSuperadminListQuery {
  pageNumber: number;
  pageSize: number;
}

/**
 * Same normalization as the admin consultant list: pageNumber >= 1,
 * pageSize clamped 1–50. Default pageSize is 20 (the list pages'
 * PAGE_SIZE).
 */
export function resolveSuperadminListQuery(
  query: SuperadminListQuery = {},
): ResolvedSuperadminListQuery {
  return {
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(50, Math.max(1, Math.floor(query.pageSize ?? 20))),
  };
}

/** Superadmin query keys — mutations invalidate the `all` prefix. */
export const superadminKeys = {
  all: ['admin', 'superadmins'] as const,
  list: (query: ResolvedSuperadminListQuery) =>
    ['admin', 'superadmins', 'list', query] as const,
} as const;

const base = '/admin/superadmins';

export const adminSuperadminApi = {
  /**
   * GET /api/admin/superadmins — SuperAdmin only (the backend enforces
   * the "SuperAdmin" policy). Returns PagedResult<AdminUserResponse>,
   * ordered by CreatedAt descending (newest first). Errors use the
   * standard envelope.
   */
  listSuperadmins(query: SuperadminListQuery = {}): Promise<PagedResult<AdminUserResponse>> {
    const { pageNumber, pageSize } = resolveSuperadminListQuery(query);
    return apiFetch<PagedResult<AdminUserResponse>>(base, { query: { pageNumber, pageSize } });
  },

  /**
   * POST /api/admin/superadmins — SuperAdmin only. 201 Created with
   * the new AdminUserResponse. Errors use the standard envelope: 400
   * VALIDATION_ERROR (missing field), 409 EMAIL_ALREADY_EXISTS /
   * PHONE_ALREADY_EXISTS.
   */
  createSuperadmin(request: CreateSuperadminRequest): Promise<AdminUserResponse> {
    return apiFetch<AdminUserResponse>(base, { method: 'POST', body: request });
  },

  /**
   * PATCH /api/admin/superadmins/{userId}/status — SuperAdmin only.
   * 200 with the updated AdminUserResponse. Deactivating also revokes
   * the account's refresh tokens server-side. Errors use the standard
   * envelope: 404 USER_NOT_FOUND, 409 CANNOT_DEACTIVATE_SELF /
   * LAST_SUPERADMIN_PROTECTED (deactivation guards — activation has
   * no guards).
   */
  updateSuperadminStatus(
    userId: string,
    request: UpdateSuperadminStatusRequest,
  ): Promise<AdminUserResponse> {
    return apiFetch<AdminUserResponse>(`${base}/${userId}/status`, {
      method: 'PATCH',
      body: request,
    });
  },
};
