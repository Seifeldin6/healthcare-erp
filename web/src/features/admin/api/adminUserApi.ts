import { apiFetch } from '@/shared/api/client';

/**
 * AdminUserRole (`AdminEndpoints.cs` —
 * `CreateStaffUser` accepts exactly these four roles; anything else
 * is 400 VALIDATION_ERROR).
 */
export type AdminUserRole = 'TenantAdmin' | 'Doctor' | 'Reception' | 'Nurse';

export const ADMIN_USER_ROLES: readonly AdminUserRole[] = [
  'TenantAdmin',
  'Doctor',
  'Reception',
  'Nurse',
] as const;

/**
 * AdminUserResponse (`AdminEndpoints.cs`).
 * `role` stays a plain string: the same shape is returned for status
 * updates, whose target can be any account (a SuperAdmin — the 409
 * guards —, a consultant, a patient), not just one of the four
 * creatable roles. `tenantId` is null for platform-wide accounts.
 * `email`, `phoneNumber` and `fullName` are null when the account is a
 * patient's: the platform owner may suspend a patient account but never
 * receives the patient's personal data.
 */
export interface AdminUserResponse {
  id: string;
  tenantId: string | null;
  email: string | null;
  phoneNumber: string | null;
  fullName: string | null;
  role: string;
  isActive: boolean;
  createdAtUtc: string;
}

/**
 * CreateStaffUserRequest (`AdminEndpoints.cs`).
 * `tenantId` must be an existing tenant — the backend returns 404
 * TENANT_NOT_FOUND otherwise. `reason` is the optional audit reason.
 */
export interface CreateAdminUserRequest {
  tenantId: string;
  email: string;
  phoneNumber: string;
  password: string;
  fullName: string;
  role: AdminUserRole;
  reason: string | null;
}

/**
 * UpdateAccountStatusRequest (`AdminEndpoints.cs`). Deactivating also
 * revokes the user's active refresh tokens and sessions server-side.
 * `reason` is the optional audit reason (at most 1000 characters,
 * `UpdateAccountStatusRequestValidator`).
 */
export interface UpdateAdminUserStatusRequest {
  isActive: boolean;
  reason: string | null;
}

const base = '/admin/users';

/**
 * Query keys for admin users. The backend has no users list for
 * SuperAdmin (no GET /api/admin/users; GET /api/tenant/staff is
 * TenantAdmin-only), so the only key is the feature root. The lists
 * that DO show accounts — the console's consultant subscribers and
 * GET /api/admin/superadmins — are invalidated by the status mutation.
 */
export const adminUserKeys = {
  all: ['admin', 'users'] as const,
} as const;

export const adminUserApi = {
  /**
   * POST /api/admin/users — SuperAdmin only. 201 AdminUserResponse.
   * Errors: 400 VALIDATION_ERROR (missing field or a role outside
   * the four creatable roles), 404 TENANT_NOT_FOUND, 409
   * EMAIL_ALREADY_EXISTS / PHONE_ALREADY_EXISTS.
   */
  createUser(request: CreateAdminUserRequest): Promise<AdminUserResponse> {
    return apiFetch<AdminUserResponse>(base, { method: 'POST', body: request });
  },

  /**
   * PATCH /api/admin/users/{userId}/status — SuperAdmin only, any
   * account (deleted accounts are 404). 200 AdminUserResponse.
   * Errors: 404 USER_NOT_FOUND, 409 CANNOT_DEACTIVATE_SELF
   * (deactivating your own SuperAdmin account) /
   * LAST_SUPERADMIN_PROTECTED (deactivating the last active
   * SuperAdmin) — only when the target is a SuperAdmin.
   */
  updateUserStatus(
    userId: string,
    request: UpdateAdminUserStatusRequest,
  ): Promise<AdminUserResponse> {
    return apiFetch<AdminUserResponse>(`${base}/${userId}/status`, {
      method: 'PATCH',
      body: request,
    });
  },
};
