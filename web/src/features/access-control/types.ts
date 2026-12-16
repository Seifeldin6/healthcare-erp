/**
 * Application-level access model, normalized from GET /api/core/me
 * (backend `ProfileEndpoints.cs`, `CurrentUserProfileResponse`).
 *
 * The backend has no permissions catalogue and no entitlements endpoint:
 * authorization is role-based (policies in Program.cs) plus a per-tenant
 * module gate (`ModuleGate.cs`). `/core/me` returns the caller's tenant
 * modules with an access level:
 * - `Enabled`   — full access;
 * - `ReadOnly`  — the module subscription is pending, expired, suspended or
 *   removed: reads still work, new activity answers 403 SUBSCRIPTION_INACTIVE;
 * - `NotEnabled` — every call answers 403 MODULE_NOT_ENABLED.
 *
 * Callers WITHOUT a tenant (SuperAdmin, independent consultants) are never
 * module-gated by the backend, so every module counts as enabled for them.
 */
export type ModuleKey = 'consultation' | 'hospitalBookings' | 'inpatient';

export const MODULE_KEYS: readonly ModuleKey[] = ['consultation', 'hospitalBookings', 'inpatient'];

/** Backend module names (`ModuleNames.cs`) for each frontend module key. */
export const BACKEND_MODULE_NAMES: Record<ModuleKey, string> = {
  consultation: 'Consultations',
  hospitalBookings: 'HospitalBookings',
  inpatient: 'Inpatient',
};

export type ModuleAccessLevel = 'Enabled' | 'ReadOnly' | 'NotEnabled';

/**
 * Kept for compatibility with older code paths. `/core/me` carries no
 * subscription status (a ReadOnly module is how the backend reports an
 * inactive subscription), so this is always null today.
 */
export type SubscriptionStatus = 'active' | 'expired' | 'suspended';

export interface CurrentProfile {
  userId: string;
  fullName: string;
  email: string | null;
  role: string;
  preferredLocale: string | null;
  tenantId: string | null;
  tenantName: string | null;
  branchId: string | null;
  branchName: string | null;
  sessionId: string | null;
  deviceId: string | null;
  branchSelectionRequired: boolean;
  photoUrl: string | null;
}

export interface Entitlements {
  tenant: { id: string; name: string } | null;
  planName: string | null;
  subscriptionStatus: SubscriptionStatus | null;
  /** Modules the caller can open (Enabled or ReadOnly). */
  modules: ModuleKey[];
  /** Access level per module (always 'Enabled' for callers without a tenant). */
  moduleAccess?: Record<ModuleKey, ModuleAccessLevel>;
  /** The backend issues no permission keys today; kept for the policy API. */
  permissions: string[];
  /** The signed-in user's profile (name, tenant, branch). Null only in old fixtures. */
  profile?: CurrentProfile | null;
}
