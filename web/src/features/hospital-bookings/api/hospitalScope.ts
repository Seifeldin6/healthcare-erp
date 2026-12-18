import type { HospitalCenterResponse } from './types';

/**
 * Hospitals belonging to one tenant.
 *
 * `GET /api/hospital-bookings/hospitals` has no server-side tenant filter —
 * it returns every active hospital of every tenant — so Doctor views must
 * filter client-side by the session tenantId. A null/undefined tenantId
 * matches nothing: never fall back to "all" for a scoped role.
 */
export function tenantHospitals(
  hospitals: readonly HospitalCenterResponse[],
  tenantId: string | null | undefined,
): HospitalCenterResponse[] {
  if (!tenantId) return [];
  return hospitals.filter((h) => h.tenantId === tenantId);
}

/** Default hospital for a scoped view: the first of the tenant's hospitals. */
export function firstTenantHospital(
  hospitals: readonly HospitalCenterResponse[],
  tenantId: string | null | undefined,
): HospitalCenterResponse | null {
  return tenantHospitals(hospitals, tenantId)[0] ?? null;
}
