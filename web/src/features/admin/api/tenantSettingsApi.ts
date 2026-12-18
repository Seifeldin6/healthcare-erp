import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/**
 * Tenant settings — hospital centers (repo backend 679a664,
 * `HospitalDirectoryEndpoints.cs`, policy "TenantAdmin" for the
 * PATCH).
 *
 * THERE IS NO tenant settings GET. The current value is read via
 * GET /api/hospital-bookings/hospitals (any authenticated user; the
 * global list of active centers, ordered by name, paged) and
 * filtered client-side by the session tenantId — see
 * `useTenantCenters` in `../hooks/useTenantSettings.ts`.
 *
 * `HospitalCenterResponse` field names are the backend record's
 * (PascalCase in C#, camelCase over the wire): `id, tenantId, name,
 * centerType, address, phone, allowReceptionRescheduleOrSwap,
 * isActive, departments`.
 */
export type { HospitalCenterResponse } from '@/features/hospital-bookings/api/types';
import type { HospitalCenterResponse } from '@/features/hospital-bookings/api/types';

/**
 * UpdateTenantSettingsRequest (repo backend 679a664,
 * `HospitalDirectoryEndpoints.cs:79`). `hospitalCenterId` null =
 * update ALL of the tenant's centers; set = update that one center.
 * `reason` is the optional audit reason (nullable, no handler
 * validation — blank sends null).
 */
export interface UpdateTenantSettingsRequest {
  allowReceptionRescheduleOrSwap: boolean;
  hospitalCenterId: string | null;
  reason: string | null;
}

/** Query keys for the tenant settings centers list. */
export const tenantSettingsKeys = {
  all: ['tenant', 'settings'] as const,
  centers: ['tenant', 'settings', 'centers'] as const,
} as const;

export const tenantSettingsApi = {
  /**
   * GET /api/hospital-bookings/hospitals — any authenticated user.
   * Global list of ACTIVE centers, ordered by name, paged. The
   * caller filters client-side by its own tenantId (there is no
   * tenant filter on the endpoint). Page 1, pageSize 100 — a tenant
   * has far fewer centers than that, so one page is the whole list.
   */
  listCenters(): Promise<PagedResult<HospitalCenterResponse>> {
    return apiFetch<PagedResult<HospitalCenterResponse>>('/hospital-bookings/hospitals', {
      query: { pageNumber: 1, pageSize: 100 },
    });
  },

  /**
   * PATCH /api/tenant/settings — TenantAdmin only. 200 with the
   * updated HospitalCenterResponse. With `hospitalCenterId` set it
   * updates that one center (404 HOSPITAL_NOT_FOUND when missing,
   * 403 FORBIDDEN when it belongs to another tenant); null updates
   * ALL the tenant's centers (404 HOSPITAL_NOT_FOUND when the tenant
   * has none). 403 FORBIDDEN with no tenant context.
   */
  updateSettings(
    request: UpdateTenantSettingsRequest,
  ): Promise<HospitalCenterResponse> {
    return apiFetch<HospitalCenterResponse>('/tenant/settings', {
      method: 'PATCH',
      body: request,
    });
  },
};

/**
 * Friendly error keys for the tenant settings PATCH (repo backend
 * 679a664, `HospitalDirectoryEndpoints.cs:79`): 404
 * HOSPITAL_NOT_FOUND, 403 FORBIDDEN (no tenant context, or another
 * tenant's center), 400 VALIDATION_ERROR. A 401 means the session
 * expired (the client already tried its one refresh) — no settings
 * key exists for it, so it falls through to the raw message.
 * Anything unmapped returns null and the hook toasts the raw error.
 */
export function tenantSettingsErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.status === 404) return 'tenant.settings.errors.notFound';
    if (e.status === 403) return 'tenant.settings.errors.forbidden';
    if (e.status === 400) return 'tenant.settings.errors.validation';
  }
  return null;
}
